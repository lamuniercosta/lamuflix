import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ComponentProps } from 'react';
import type { components } from '../../api/types';
import { installMediaStubs, type MediaStubHandle } from '../../test/mediaElement';
import { server } from '../../test/server';
import BrowserPlayer from './BrowserPlayer';
import {
  ERROR_COPY,
  LOADING_COPY,
  PREPARING_COPY,
  playerRegionLabel,
  retryLabel,
} from './playerCopy';
import { STREAM_PROBLEM_TYPES } from './hlsDiscovery';
import type { AttachHlsOptions, HlsAttachment } from './hlsAdapter';

type ProblemDetails = components['schemas']['ProblemDetails'];

const PLAYLIST = '#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-ENDLIST\n';
const PLAYLIST_PATH = '*/api/movies/:id/stream/hls/index.m3u8';

const hlsHarness = vi.hoisted(() => ({
  attach: vi.fn(),
  handles: [] as Array<{ destroy: ReturnType<typeof vi.fn> }>,
}));

vi.mock('./hlsAdapter', () => ({ attachHlsPlaylist: hlsHarness.attach }));

let media: MediaStubHandle;

function problem(type: string, status: number): ProblemDetails {
  return { type, title: 'A title that must not decide behaviour', status, traceId: 'trace-1' };
}

function servePlaylistOnce(body: string, status = 200): void {
  let calls = 0;
  server.use(
    http.get(PLAYLIST_PATH, () => {
      calls += 1;
      if (calls > 1) return new HttpResponse(PLAYLIST, { status: 200 });
      return new HttpResponse(body, {
        status,
        headers: { 'Content-Type': 'application/vnd.apple.mpegurl' },
      });
    }),
  );
}

function servePlaylist(body: string, status = 200, headers?: Record<string, string>): void {
  server.use(
    http.get(
      PLAYLIST_PATH,
      () =>
        new HttpResponse(body, {
          status,
          headers: { 'Content-Type': 'application/vnd.apple.mpegurl', ...headers },
        }),
    ),
  );
}

function serveProblem(payload: ProblemDetails, status: number): void {
  server.use(
    http.get(PLAYLIST_PATH, () =>
      HttpResponse.json(payload, {
        status,
        headers: { 'Retry-After': '5' },
      }),
    ),
  );
}

function renderPlayer(props: Partial<ComponentProps<typeof BrowserPlayer>> = {}) {
  return render(
    <BrowserPlayer title="Dune" movieId={1} streamUrl="/api/movies/1/stream" {...props} />,
  );
}

function playerElement(): HTMLElement {
  return screen.getByRole('region', { name: playerRegionLabel('Dune') });
}

function videoElement(): HTMLVideoElement {
  const element = playerElement().querySelector('video');
  if (!element) throw new Error('expected a video element');
  return element;
}

function lastOptions(): AttachHlsOptions {
  const calls = hlsHarness.attach.mock.calls;
  const options = calls.at(-1)?.[0] as AttachHlsOptions | undefined;
  if (!options) throw new Error('expected an hls.js attachment');
  return options;
}

beforeEach(() => {
  media = installMediaStubs();
  hlsHarness.attach.mockReset();
  hlsHarness.handles.length = 0;
  hlsHarness.attach.mockImplementation(async () => {
    const handle = { destroy: vi.fn() };
    hlsHarness.handles.push(handle);
    return handle as HlsAttachment;
  });
});

afterEach(() => {
  vi.useRealTimers();
  media.restore();
  vi.restoreAllMocks();
});

describe('BrowserPlayer HLS discovery', () => {
  it('attaches hls.js to the media-chrome video after a 200 playlist', async () => {
    servePlaylist(PLAYLIST);
    renderPlayer();

    await waitFor(() => expect(hlsHarness.attach).toHaveBeenCalledTimes(1));
    const options = lastOptions();
    expect(options.playlistUrl).toBe('/api/movies/1/stream/hls/index.m3u8');
    expect(options.video).toBe(videoElement());
    expect(options.startPosition).toBe(0);
    expect(media.calls).not.toContain('src:/api/movies/1/stream');
  });

  it('uses the direct stream path for the named direct-play 409 without attaching hls.js', async () => {
    serveProblem(problem(STREAM_PROBLEM_TYPES.directPlay, 409), 409);
    renderPlayer();

    await waitFor(() => expect(media.calls).toContain('src:/api/movies/1/stream'));
    expect(hlsHarness.attach).not.toHaveBeenCalled();
  });

  it('shows Preparing for the named 503, then proceeds after the ruled 5 s', async () => {
    servePlaylistOnce(JSON.stringify(problem(STREAM_PROBLEM_TYPES.preparing, 503)), 503);
    renderPlayer();
    expect(await screen.findByText(PREPARING_COPY)).toBeInTheDocument();
    await waitFor(() => expect(hlsHarness.attach).toHaveBeenCalledTimes(1), { timeout: 8000 });
    expect(screen.queryByText(PREPARING_COPY)).toBeNull();
  });

  it('turns an unexpected catalog response into Error without attaching hls.js', async () => {
    serveProblem(problem(STREAM_PROBLEM_TYPES.generationFailed, 500), 500);
    renderPlayer();

    expect(await screen.findByText(ERROR_COPY)).toBeInTheDocument();
    expect(hlsHarness.attach).not.toHaveBeenCalled();
  });

  it('keeps Loading during fragment retries and reaches Error when retries are exhausted', async () => {
    const deferred = media.deferNextPlay();
    servePlaylist(PLAYLIST);
    const view = renderPlayer();
    await waitFor(() => expect(hlsHarness.attach).toHaveBeenCalledTimes(1));
    expect(screen.getByText(LOADING_COPY)).toBeInTheDocument();

    act(() => lastOptions().onRetry?.());
    expect(screen.getByText(LOADING_COPY)).toBeInTheDocument();
    expect(screen.queryByText(PREPARING_COPY)).toBeNull();

    act(() => lastOptions().onFatal?.(new Error('fragLoadError')));
    expect(await screen.findByText(ERROR_COPY)).toBeInTheDocument();

    deferred.resolve();
    view.unmount();
  });

  it('treats a fatal authorization failure as Error with no retry stall', async () => {
    const deferred = media.deferNextPlay();
    servePlaylist(PLAYLIST);
    renderPlayer();
    await waitFor(() => expect(hlsHarness.attach).toHaveBeenCalledTimes(1));
    const retry = vi.fn();
    lastOptions().onRetry = retry;

    act(() => lastOptions().onFatal?.(new Error('authorization failed')));

    expect(await screen.findByText(ERROR_COPY)).toBeInTheDocument();
    expect(retry).not.toHaveBeenCalled();
    deferred.resolve();
  });

  it('resumes from the saved position on the manual retry button', async () => {
    servePlaylist(PLAYLIST);
    renderPlayer();
    await waitFor(() => expect(hlsHarness.attach).toHaveBeenCalledTimes(1));
    const element = videoElement();
    media.setSeekable(element, [[0, 3600]]);
    element.dispatchEvent(new Event('loadedmetadata'));
    element.currentTime = 33;
    element.dispatchEvent(new Event('playing'));

    act(() => {
      element.dispatchEvent(new Event('error'));
    });
    expect(await screen.findByRole('alert')).toHaveTextContent(ERROR_COPY);

    fireEvent.click(screen.getByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(hlsHarness.attach).toHaveBeenCalledTimes(2));
    expect(lastOptions().startPosition).toBe(33);
  });

  it('destroys hls.js on movie change and unmount', async () => {
    servePlaylist(PLAYLIST);
    const { rerender, unmount } = renderPlayer();
    await waitFor(() => expect(hlsHarness.attach).toHaveBeenCalledTimes(1));

    await act(async () => {
      rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    });
    await waitFor(() => expect(hlsHarness.attach).toHaveBeenCalledTimes(2));
    expect(hlsHarness.handles[0].destroy).toHaveBeenCalledTimes(1);

    unmount();
    expect(hlsHarness.handles[1].destroy).toHaveBeenCalledTimes(1);
  });
});
