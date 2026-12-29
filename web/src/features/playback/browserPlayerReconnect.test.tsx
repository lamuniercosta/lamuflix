import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useLayoutEffect } from 'react';
import BrowserPlayer from './BrowserPlayer';
import { useBrowserPlayer, type BrowserPlayerControls } from './useBrowserPlayer';
import { autoplayDenial, installMediaStubs, type MediaStubHandle } from '../../test/mediaElement';
import { server } from '../../test/server';
import {
  AUTOPLAY_BLOCKED_COPY,
  ERROR_COPY,
  LOADING_COPY,
  playerRegionLabel,
  retryLabel,
} from './playerCopy';

const realSetTimeout = globalThis.setTimeout;
const STREAM = '/api/movies/1/stream';
const STREAM2 = '/api/movies/2/stream';
let media: MediaStubHandle;

function region(title = 'Dune'): HTMLElement {
  return screen.getByRole('region', { name: playerRegionLabel(title) });
}

function video(title = 'Dune'): HTMLVideoElement {
  const element = region(title).querySelector('video');
  if (!element) throw new Error('expected a video element');
  return element;
}

function renderPlayer(props: Partial<Parameters<typeof BrowserPlayer>[0]> = {}) {
  return render(<BrowserPlayer title="Dune" movieId={1} streamUrl={STREAM} {...props} />);
}

function srcCount(source = STREAM): number {
  return media.calls.filter((call) => call === `src:${source}`).length;
}

async function settlePlayback(source = STREAM): Promise<void> {
  await waitFor(() => expect(media.calls).toContain(`src:${source}`));
  await waitFor(() => expect(media.calls).toContain('play'));
}

function giveMetadata(element: HTMLVideoElement): void {
  media.setSeekable(element, [[0, 3600]]);
  element.dispatchEvent(new Event('loadedmetadata'));
}

function setErrorCode(element: HTMLVideoElement, code: number): void {
  Object.defineProperty(element, 'error', {
    configurable: true,
    value: { code, name: 'MediaError', message: '' },
  });
}

async function chromeNetworkError(element: HTMLVideoElement): Promise<void> {
  setErrorCode(element, 2);
  (element as unknown as Record<string, unknown>).__paused = true;
  await act(async () => {
    element.dispatchEvent(new Event('error'));
    element.dispatchEvent(new Event('pause'));
  });
}

function clearErrorCode(element: HTMLVideoElement): void {
  Object.defineProperty(element, 'error', { configurable: true, value: null });
}

function fakeTimers(): void {
  vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval'] });
}

function mockNow(start = 1_000_000) {
  let now = start;
  vi.spyOn(Date, 'now').mockImplementation(() => now);
  return {
    advance(ms: number): void {
      now += ms;
    },
  };
}

function renderHookControls(element: HTMLVideoElement) {
  let controls: BrowserPlayerControls | null = null;
  function Harness() {
    const player = useBrowserPlayer({ streamUrl: STREAM, movieId: 1 });
    const videoRef = player.videoRef;
    useLayoutEffect(() => {
      videoRef.current = element;
    });
    useLayoutEffect(() => {
      controls = player;
    });
    return null;
  }
  const view = render(<Harness />);
  return {
    view,
    get controls(): BrowserPlayerControls {
      if (!controls) throw new Error('expected hook controls');
      return controls;
    },
  };
}

function playSteps(element: HTMLVideoElement, to: number, step = 0.5): void {
  act(() => {
    element.dispatchEvent(new Event('playing'));
    let current = element.currentTime;
    while (current < to - 0.000_001) {
      current = Math.min(to, current + step);
      element.currentTime = current;
      element.dispatchEvent(new Event('timeupdate'));
    }
    element.dispatchEvent(new Event('playing'));
  });
}

async function advance(ms: number): Promise<void> {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(ms);
  });
}

async function realDelay(ms: number): Promise<void> {
  await new Promise((resolve) => realSetTimeout(resolve, ms));
}

async function advanceToNextSource(ms: number, expected: number, source = STREAM): Promise<void> {
  const deadline = performance.now() + 4000;
  await advance(ms);
  for (
    let step = 0;
    step < 60 && srcCount(source) !== expected && performance.now() < deadline;
    step += 1
  ) {
    await advance(1000);
    await realDelay(10);
  }
  vi.useRealTimers();
  await waitFor(() => expect(srcCount(source)).toBe(expected));
}

async function flush(ms = 30): Promise<void> {
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, ms));
  });
}

beforeEach(() => {
  media = installMediaStubs();
  window.localStorage.clear();
});

afterEach(() => {
  vi.useRealTimers();
  media.restore();
  vi.restoreAllMocks();
});

describe('BrowserPlayer network reconnect', () => {
  it('retries by itself after a code 2 error past metadata and resumes the saved position', async () => {
    const onDiagnostic = vi.fn();
    renderPlayer({ onDiagnostic });
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.volume = 0.4;
    element.muted = true;
    element.playbackRate = 1.5;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });

    expect(screen.getByText(LOADING_COPY)).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(onDiagnostic).toHaveBeenCalledTimes(1);
    expect(onDiagnostic).toHaveBeenCalledWith({ mediaErrorCode: 2, networkState: 0 });

    await advance(999);
    expect(srcCount()).toBe(1);
    await advanceToNextSource(1, 2);

    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    expect(element.volume).toBe(0.4);
    expect(element.muted).toBe(true);
    expect(element.playbackRate).toBe(1.5);
    expect(media.calls.filter((call) => call === 'play')).toHaveLength(2);
  });

  it('schedules the next try after a failed play and a repeated element error, keeping the first saved position', async () => {
    const onDiagnostic = vi.fn();
    renderPlayer({ onDiagnostic });
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 10;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    element.currentTime = 0;
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    expect(onDiagnostic).toHaveBeenCalledTimes(1);

    const failedPlay = media.deferNextPlay();
    await advanceToNextSource(1000, 2);
    await act(async () => {
      failedPlay.reject(new Error('network still down'));
    });
    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getByText(LOADING_COPY)).toBeInTheDocument();
    expect(onDiagnostic).toHaveBeenCalledTimes(1);

    fakeTimers();
    element.currentTime = 3;
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advance(1999);
    expect(srcCount()).toBe(2);
    await advanceToNextSource(1, 3);

    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(10);
    expect(onDiagnostic).toHaveBeenCalledTimes(1);
  });

  it('schedules the next try after a failed discovery during reconnect', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 20;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });

    let answers = 0;
    server.use(
      http.get('*/api/movies/:id/stream/hls/index.m3u8', () => {
        answers += 1;
        return HttpResponse.json(
          { type: '/problems/stream-generation-failed', status: 500 },
          { status: 500 },
        );
      }),
    );
    await advance(1000);
    const answerDeadline = performance.now() + 4000;
    while (answers === 0 && performance.now() < answerDeadline) {
      await realDelay(10);
      await advance(100);
    }
    expect(answers).toBe(1);
    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getByText(LOADING_COPY)).toBeInTheDocument();
    expect(srcCount()).toBe(1);

    await advance(1000);
    expect(srcCount()).toBe(1);

    server.resetHandlers();
    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(20);
  });

  it('shows the error after 90 s without success and reports only the first and final diagnostic', async () => {
    const onDiagnostic = vi.fn();
    renderPlayer({ onDiagnostic });
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });

    let expected = 1;
    for (let attempt = 0; attempt < 40 && !screen.queryByRole('alert'); attempt += 1) {
      await advance(4000);
      for (
        let step = 0;
        step < 20 && srcCount() === expected && !screen.queryByRole('alert');
        step += 1
      ) {
        await advance(1000);
      }
      if (screen.queryByRole('alert')) break;
      expected = srcCount();
      expect(onDiagnostic).toHaveBeenCalledTimes(1);
      await act(async () => {
        element.dispatchEvent(new Event('error'));
      });
    }

    vi.useRealTimers();
    expect(await screen.findByRole('alert')).toHaveTextContent(ERROR_COPY);
    expect(onDiagnostic).toHaveBeenCalledTimes(2);
    fakeTimers();
    const before = srcCount();
    await advance(20000);
    vi.useRealTimers();
    await flush();
    expect(srcCount()).toBe(before);
  });

  it('treats codes 1, 3 and 4 and a code 2 before any metadata as terminal errors', async () => {
    for (const code of [1, 3, 4]) {
      const view = renderPlayer();
      await settlePlayback();
      const element = video();
      giveMetadata(element);
      element.currentTime = 30;
      fakeTimers();
      setErrorCode(element, code);
      await act(async () => {
        element.dispatchEvent(new Event('error'));
      });
      expect(screen.getByRole('alert')).toHaveTextContent(ERROR_COPY);
      await advance(10000);
      vi.useRealTimers();
      expect(srcCount()).toBe(1);
      view.unmount();
      media.calls.length = 0;
    }

    const view = renderPlayer();
    await settlePlayback();
    const element = video();
    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    expect(screen.getByRole('alert')).toHaveTextContent(ERROR_COPY);
    await advance(10000);
    vi.useRealTimers();
    expect(srcCount()).toBe(1);
    view.unmount();
  });

  it('continues the waiting steps until 5 s have really been played since the reconnect', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    playSteps(element, 44);

    fakeTimers();
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advance(1000);
    expect(srcCount()).toBe(2);
    await advanceToNextSource(1000, 3);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(44);

    playSteps(element, 49);

    fakeTimers();
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advance(999);
    expect(srcCount()).toBe(3);
    await advanceToNextSource(1, 4);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(49);
  });

  it('stays paused at the saved position when the film was paused', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 20;
    element.pause();

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    media.calls.length = 0;
    await advanceToNextSource(1000, 1);

    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(20);
    expect(media.calls).not.toContain('play');
  });

  it('goes on by itself after a reconnect when the film was playing at a Chrome-style error', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    await chromeNetworkError(element);
    await advanceToNextSource(1000, 2);

    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    expect(media.calls.filter((call) => call === 'play')).toHaveLength(2);
  });

  it('stays buffering while reconnecting after the pause event that follows the error', async () => {
    const element = document.createElement('video');
    document.body.append(element);
    const harness = renderHookControls(element);
    await waitFor(() => expect(srcCount()).toBe(1));
    media.setSeekable(element, [[0, 3600]]);
    element.dispatchEvent(new Event('loadedmetadata'));
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    await chromeNetworkError(element);
    expect(harness.controls.status).toBe('buffering');
    harness.view.unmount();
    element.remove();
  });

  it('stays paused after a reconnect when the viewer paused before the cut', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 20;
    element.pause();

    fakeTimers();
    await chromeNetworkError(element);
    media.calls.length = 0;
    await advanceToNextSource(1000, 1);

    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(20);
    expect(media.calls).not.toContain('play');
  });

  it('stays paused after a reconnect when the viewer paused while the picture stood still before the error', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 20;
    element.dispatchEvent(new Event('playing'));
    element.dispatchEvent(new Event('waiting'));
    element.pause();

    fakeTimers();
    await chromeNetworkError(element);
    media.calls.length = 0;
    await advanceToNextSource(1000, 1);

    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(20);
    expect(media.calls).not.toContain('play');
  });

  it('goes on by itself after a second Chrome-style error following an earlier reconnect', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    await chromeNetworkError(element);
    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    clearErrorCode(element);
    playSteps(element, 47);

    fakeTimers();
    await chromeNetworkError(element);
    await advanceToNextSource(2000, 3);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(47);
    expect(media.calls.filter((call) => call === 'play')).toHaveLength(3);
  });

  it('resumes from the error element position even without a seekable range', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    element.dispatchEvent(new Event('loadedmetadata'));
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advanceToNextSource(1000, 2);

    element.currentTime = 0;
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
  });

  it('keeps the autoplay-blocked state when a reconnect attempt is refused by autoplay', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 15;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    const refused = media.deferNextPlay();
    await advanceToNextSource(1000, 2);
    await act(async () => {
      refused.reject(autoplayDenial());
    });
    expect(await screen.findByText(AUTOPLAY_BLOCKED_COPY)).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('resumes from the saved position on the manual retry button', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 33;

    setErrorCode(element, 4);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    expect(await screen.findByRole('alert')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(srcCount()).toBe(2));
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(33);
  });

  it('starts a film that never played at 0 on the manual retry button', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    expect(await screen.findByRole('alert')).toBeInTheDocument();

    element.currentTime = 25;
    fireEvent.click(screen.getByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(srcCount()).toBe(2));
    expect(video().currentTime).toBe(0);
  });

  it('cancels the waiting timer on a movie change and never reuses the saved position', async () => {
    const view = renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await act(async () => {
      view.rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl={STREAM2} />);
    });
    await advance(10000);
    vi.useRealTimers();
    await waitFor(() => expect(srcCount(STREAM2)).toBe(1));
    await flush();
    expect(srcCount(STREAM)).toBe(1);
    expect(video('Heat').currentTime).toBe(0);
  });

  it('leaves no timer behind on unmount', async () => {
    const view = renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    view.unmount();
    await advance(60000);
    vi.useRealTimers();
    await flush();
    expect(srcCount()).toBe(1);
  });

  it('does not count 9 minutes after a rewind and 5 s played towards the 90 s budget', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    const now = mockNow();
    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);

    element.currentTime = 10;
    element.dispatchEvent(new Event('timeupdate'));
    playSteps(element, 15);

    now.advance(9 * 60_000);
    fakeTimers();
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    expect(screen.queryByRole('alert')).toBeNull();
    await advance(999);
    expect(srcCount()).toBe(2);
    await advanceToNextSource(1, 3);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(15);
  });

  it('does not count 10 minutes paused after a reconnect towards the 90 s budget', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.pause();

    const now = mockNow();
    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    media.calls.length = 0;
    await advanceToNextSource(1000, 1);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    expect(media.calls).not.toContain('play');

    now.advance(10 * 60_000);
    fakeTimers();
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    expect(screen.queryByRole('alert')).toBeNull();
    await advance(1000);
    expect(srcCount(STREAM)).toBe(1);
    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    expect(media.calls).not.toContain('play');
  });

  it('ignores a seek jump when counting the 5 s played since the reconnect', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);

    element.currentTime = 47;
    element.dispatchEvent(new Event('timeupdate'));

    fakeTimers();
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advance(1000);
    expect(srcCount()).toBe(2);
    await advanceToNextSource(1000, 3);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(47);
  });

  it('still ends in the error after 90 s in total when it breaks again at the same place', async () => {
    const onDiagnostic = vi.fn();
    renderPlayer({ onDiagnostic });
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    playSteps(element, 44);

    fakeTimers();
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advanceToNextSource(2000, 3);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(44);

    fakeTimers();
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    let expected = 3;
    for (let attempt = 0; attempt < 40 && !screen.queryByRole('alert'); attempt += 1) {
      await advance(4000);
      for (
        let step = 0;
        step < 20 && srcCount() === expected && !screen.queryByRole('alert');
        step += 1
      ) {
        await advance(1000);
      }
      if (screen.queryByRole('alert')) break;
      expected = srcCount();
      expect(onDiagnostic).toHaveBeenCalledTimes(1);
      await act(async () => {
        element.dispatchEvent(new Event('error'));
      });
    }
    vi.useRealTimers();
    expect(await screen.findByRole('alert')).toHaveTextContent(ERROR_COPY);
    expect(onDiagnostic).toHaveBeenCalledTimes(2);
  });

  it('saves the current position and paused state when it breaks after a reconnect', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    playSteps(element, 45);
    clearErrorCode(element);
    element.pause();
    element.currentTime = 38;
    element.dispatchEvent(new Event('timeupdate'));

    fakeTimers();
    media.calls.length = 0;
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await advance(1000);
    expect(srcCount()).toBe(0);
    await advanceToNextSource(1000, 1);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(38);
    expect(media.calls).not.toContain('play');
  });

  it('respects a pause pressed while waiting for the reconnect', async () => {
    const element = document.createElement('video');
    document.body.append(element);
    const harness = renderHookControls(element);
    await waitFor(() => expect(srcCount()).toBe(1));
    media.setSeekable(element, [[0, 3600]]);
    element.dispatchEvent(new Event('loadedmetadata'));
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    media.calls.length = 0;
    await act(async () => {
      harness.controls.togglePlay();
    });
    expect(harness.controls.status).toBe('paused');
    expect(media.calls).not.toContain('play');

    await advanceToNextSource(1000, 1);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    expect(media.calls).not.toContain('play');
    harness.view.unmount();
    element.remove();
  });

  it('respects a play pressed while waiting for the reconnect of a paused film', async () => {
    const element = document.createElement('video');
    document.body.append(element);
    const harness = renderHookControls(element);
    await waitFor(() => expect(srcCount()).toBe(1));
    media.setSeekable(element, [[0, 3600]]);
    element.dispatchEvent(new Event('loadedmetadata'));
    element.currentTime = 42;
    element.pause();

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    media.calls.length = 0;
    await act(async () => {
      harness.controls.togglePlay();
    });
    expect(harness.controls.status).toBe('buffering');
    expect(media.calls).not.toContain('play');

    await advanceToNextSource(1000, 1);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    expect(media.calls).toContain('play');
    harness.view.unmount();
    element.remove();
  });

  it('makes a seek during the wait the new saved position', async () => {
    const element = document.createElement('video');
    document.body.append(element);
    const harness = renderHookControls(element);
    await waitFor(() => expect(srcCount()).toBe(1));
    media.setSeekable(element, [[0, 3600]]);
    element.dispatchEvent(new Event('loadedmetadata'));
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    await act(async () => {
      harness.controls.seekBy(10);
    });

    await advanceToNextSource(1000, 2);
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(52);
    harness.view.unmount();
    element.remove();
  });

  it('does not jump back to the old saved position on a manual retry after playback resumed', async () => {
    renderPlayer();
    await settlePlayback();
    const element = video();
    giveMetadata(element);
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    const now = mockNow();
    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    now.advance(91_000);
    await advanceToNextSource(1000, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    vi.useRealTimers();
    expect(await screen.findByRole('alert')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(srcCount()).toBe(3));
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(42);
    playSteps(element, 90);

    setErrorCode(element, 3);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    expect(await screen.findByRole('alert')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(srcCount()).toBe(4));
    element.dispatchEvent(new Event('loadedmetadata'));
    expect(element.currentTime).toBe(90);
  });
});

describe('useBrowserPlayer reconnect cancellation', () => {
  it('cancels a waiting timer when retry is pressed', async () => {
    const element = document.createElement('video');
    document.body.append(element);
    let controls: BrowserPlayerControls | null = null;
    function Harness() {
      const player = useBrowserPlayer({ streamUrl: STREAM, movieId: 1 });
      const videoRef = player.videoRef;
      useLayoutEffect(() => {
        videoRef.current = element;
      });
      useLayoutEffect(() => {
        controls = player;
      });
      return null;
    }
    const view = render(<Harness />);
    await waitFor(() => expect(srcCount()).toBe(1));
    media.setSeekable(element, [[0, 3600]]);
    element.dispatchEvent(new Event('loadedmetadata'));
    element.currentTime = 42;
    element.dispatchEvent(new Event('playing'));

    fakeTimers();
    setErrorCode(element, 2);
    await act(async () => {
      element.dispatchEvent(new Event('error'));
    });
    if (!controls) throw new Error('expected hook controls');
    const current: BrowserPlayerControls = controls;
    await act(async () => {
      current.retry();
    });
    await advance(10000);
    vi.useRealTimers();
    await waitFor(() => expect(srcCount()).toBe(2));
    await flush();
    expect(srcCount()).toBe(2);
    view.unmount();
    element.remove();
  });
});
