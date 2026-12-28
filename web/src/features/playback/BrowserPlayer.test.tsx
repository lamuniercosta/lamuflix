import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { StrictMode, useLayoutEffect, useRef, type ComponentProps } from 'react';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import BrowserPlayer, { CLICK_ARBITRATION_MS } from './BrowserPlayer';
import { useBrowserPlayer } from './useBrowserPlayer';
import { createFakeCueList, fakeCues, type FakeCueList } from './subtitleTestDoubles';
import { autoplayDenial, installMediaStubs, type MediaStubHandle } from '../../test/mediaElement';
import { server } from '../../test/server';
import {
  AUTOPLAY_BLOCKED_COPY,
  BOOST_MIN_PERCENT,
  BOOST_VALUE_SUFFIX,
  ENDED_ANNOUNCEMENT,
  ERROR_COPY,
  LOADING_COPY,
  OPEN_LOCAL_COPY,
  SETTINGS_LABEL,
  SPEED_LABEL,
  RESET_BOOST_COPY,
  VOLUME_BOOST_LABEL,
  playbackRateLabel,
  playerRegionLabel,
  playLabel,
  openLocalLabel,
  retryLabel,
} from './playerCopy';
import {
  CLOSE_SUBTITLES_PANEL_LABEL,
  RESET_TIMING_LABEL,
  SUBTITLE_BACKGROUND_OPACITY_LABEL,
  SUBTITLE_DELAY_LABEL,
  SUBTITLE_DELAY_LATER_LABEL,
  SUBTITLE_EDGE_LABEL,
  SUBTITLE_PREVIEW_SAMPLE_COPY,
  SUBTITLES_LABEL,
  SUBTITLES_OFF_COPY,
  SUBTITLES_OPTIONS_EMPTY_COPY,
  SUBTITLES_OPTIONS_LABEL,
  SUBTITLES_TRIGGER_COPY,
  SUBTITLES_UNAVAILABLE_COPY,
  subtitlePanelLabel,
} from './subtitleCopy';
import { SUBTITLE_DELAY_KEY_PREFIX, SUBTITLE_STYLE_KEY } from './subtitlePreferences';
import {
  FIND_SUBTITLES_CLOSE_LABEL,
  FIND_SUBTITLES_COPY,
  SUBTITLE_FIND_MORE_COPY,
} from './SubtitlesTab';
import { DOWNLOAD_COUNT_PREFIX } from './FindSubtitlesDialog';

const STREAM = '/api/movies/1/stream';
const UNVERIFIED_MATCHING_STREAM = '/api/movies/1/stream?via=unverified';
let media: MediaStubHandle;
let audio = null as unknown as BoostAudioHarness;

function region(title = 'Dune'): HTMLElement {
  return screen.getByRole('region', { name: playerRegionLabel(title) });
}

function video(container: HTMLElement = region()): HTMLVideoElement {
  const element = container.querySelector('video');
  if (!element) throw new Error('expected a video element inside the player region');
  return element;
}

function controlBar(container: HTMLElement = region()): HTMLElement {
  const element = container.querySelector<HTMLElement>('media-control-bar');
  if (!element) throw new Error('expected a media control bar inside the player region');
  return element;
}

function playControl(container: HTMLElement = region()): HTMLElement {
  const element = container.querySelector<HTMLElement>('media-play-button');
  if (!element) throw new Error('expected an in-bar play control inside the player region');
  return element;
}

function renderPlayer(props: Partial<ComponentProps<typeof BrowserPlayer>> = {}) {
  return render(<BrowserPlayer title="Dune" movieId={1} streamUrl={STREAM} {...props} />);
}

async function settlePlayback(source = STREAM): Promise<void> {
  await waitFor(() => expect(media.calls).toContain(`src:${source}`));
  await waitFor(() => expect(media.calls).toContain('play'));
}

function ccTrigger(title = 'Dune'): HTMLElement {
  return within(region(title)).getByRole('button', { name: SUBTITLES_LABEL });
}

function panelId(): string {
  return ccTrigger().getAttribute('aria-controls') ?? '';
}

async function openPanel(title = 'Dune'): Promise<HTMLElement> {
  await screen.findByRole('tablist');
  return screen.getByRole('region', { name: subtitlePanelLabel(title) });
}

function gearTrigger(title = 'Dune'): HTMLElement {
  return within(region(title)).getByRole('button', { name: SETTINGS_LABEL });
}

function speedMenu(title = 'Dune'): HTMLElement {
  return settingsMenu(title);
}

function speedOptions(title = 'Dune'): HTMLElement[] {
  return settingsEntries(settingsMenu(title));
}

function speedLabels(title = 'Dune'): string[] {
  return speedOptions(title).map((option) => (option.textContent ?? '').trim());
}

function checkedSpeed(title = 'Dune'): string {
  const checked = speedOptions(title).find(
    (option) => option.getAttribute('aria-checked') === 'true',
  );
  return (checked?.textContent ?? '').trim();
}

async function openGear(title = 'Dune'): Promise<void> {
  await openSettingsSection(new RegExp(SPEED_LABEL), title);
}

async function setLiveRate(rate: number): Promise<void> {
  await act(async () => {
    const element = video();
    element.playbackRate = rate;
    element.dispatchEvent(new Event('ratechange'));
  });
}

function settingsMenu(title = 'Dune'): HTMLElement {
  const element = region(title).querySelector<HTMLElement>(
    `[role="menu"][aria-label="${SETTINGS_LABEL}"]`,
  );
  if (!element) throw new Error('expected the settings menu inside the player region');
  return element;
}

function settingsPending(title = 'Dune'): boolean {
  return settingsMenu(title).hasAttribute('hidden');
}

async function openSettings(title = 'Dune'): Promise<HTMLElement> {
  if (gearTrigger(title).getAttribute('aria-expanded') !== 'true') {
    fireEvent.click(gearTrigger(title));
  }
  await waitFor(() => expect(settingsPending(title)).toBe(false));
  return settingsMenu(title);
}

async function openSettingsSection(label: string | RegExp, title = 'Dune'): Promise<HTMLElement> {
  const menu = await openSettings(title);
  fireEvent.click(within(menu).getByRole('menuitem', { name: label }));
  await waitFor(() => expect(within(menu).getAllByRole('menuitemradio').length).toBeGreaterThan(0));
  return menu;
}

function settingsEntries(menu: HTMLElement): HTMLElement[] {
  return within(menu).queryAllByRole('menuitemradio');
}

beforeEach(() => {
  media = installMediaStubs();
  window.localStorage.clear();
});

afterEach(() => {
  audio?.restore();
  audio = null as unknown as BoostAudioHarness;
  media.restore();
  vi.restoreAllMocks();
  vi.useRealTimers();
  Reflect.deleteProperty(document, 'fullscreenElement');
  Reflect.deleteProperty(document, 'exitFullscreen');
});

describe('BrowserPlayer region', () => {
  it('renders one labelled region with a single video element and labelled chrome', async () => {
    media.deferNextPlay();
    renderPlayer();

    const playerRegion = region();
    expect(playerRegion.querySelectorAll('video')).toHaveLength(1);
    expect(within(playerRegion).getByText(LOADING_COPY)).toBeInTheDocument();

    const labels = Array.from(playerRegion.querySelectorAll('media-control-bar *'))
      .map((element) => element.getAttribute('aria-label') ?? '')
      .join(' ');
    expect(labels).toMatch(/play|pause/i);
    expect(labels).toMatch(/mute/i);
    expect(labels).toMatch(/fullscreen/i);

    const seekRange = playerRegion.querySelector('media-time-range') as HTMLElement & {
      shadowRoot: ShadowRoot;
    };
    const seekInput = seekRange.shadowRoot.querySelector('input');
    expect(seekInput?.getAttribute('aria-label')).toBe('seek');
    expect(seekInput?.getAttribute('type')).toBe('range');
  });

  it('moves focus into the region when it opens', async () => {
    renderPlayer();

    await waitFor(() => expect(region()).toHaveFocus());
  });

  it('requests the stream and reflects native playing state', async () => {
    renderPlayer();
    await settlePlayback();

    expect(media.calls).toContain(`src:${STREAM}`);
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    expect(screen.queryByText(LOADING_COPY)).toBeNull();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('does not treat buffering as a terminal failure', async () => {
    renderPlayer();
    await settlePlayback();

    await act(async () => {
      video().dispatchEvent(new Event('waiting'));
    });
    expect(screen.queryByText(ERROR_COPY)).toBeNull();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getByText(LOADING_COPY)).toBeInTheDocument();
  });
});

describe('BrowserPlayer autoplay denial', () => {
  it('keeps an explicit in-bar Play control and shows no terminal error', async () => {
    const play = media.deferNextPlay();
    renderPlayer();
    await settlePlayback();

    await act(async () => {
      play.reject(autoplayDenial());
    });

    expect(await screen.findByText(AUTOPLAY_BLOCKED_COPY)).toBeInTheDocument();
    expect(screen.queryByText(ERROR_COPY)).toBeNull();
    expect(region().querySelectorAll('media-play-button')).toHaveLength(1);

    media.calls.length = 0;
    fireEvent.click(playControl());
    await waitFor(() => expect(media.calls).toEqual(['play']));
  });
});

describe('BrowserPlayer terminal failure', () => {
  it('shows generic copy and retries the same source from the beginning', async () => {
    renderPlayer();
    await settlePlayback();

    await act(async () => {
      const element = video();
      element.currentTime = 90;
      element.dispatchEvent(new Event('error'));
    });

    expect(await screen.findByRole('alert')).toHaveTextContent(ERROR_COPY);
    expect(region().textContent).not.toMatch(/http|status|codec|\.mp4/i);

    media.calls.length = 0;
    fireEvent.click(screen.getByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(media.calls).toContain(`src:${STREAM}`));
    expect(media.calls.indexOf('pause')).toBeLessThan(media.calls.indexOf(`src:${STREAM}`));
    expect(media.calls.indexOf(`src:${STREAM}`)).toBeLessThan(media.calls.indexOf('play'));
    expect(video().currentTime).toBe(0);
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('never retries automatically and reports only safe diagnostics', async () => {
    const onDiagnostic = vi.fn();
    renderPlayer({ onDiagnostic });
    await settlePlayback();

    await act(async () => {
      video().dispatchEvent(new Event('error'));
    });

    expect(await screen.findByRole('alert')).toHaveTextContent(ERROR_COPY);
    await new Promise((resolve) => setTimeout(resolve, 30));
    expect(media.calls.filter((call) => call === 'play')).toHaveLength(1);
    expect(onDiagnostic).toHaveBeenCalled();
    const diagnostic = onDiagnostic.mock.calls.at(-1)?.[0];
    expect(Object.keys(diagnostic).sort()).toEqual(['mediaErrorCode', 'networkState']);
    expect(JSON.stringify(diagnostic)).not.toMatch(/stream|\/api|http/i);
  });

  it('offers the explicit local action only when capability is true and never invokes it', async () => {
    const onOpenLocal = vi.fn();
    const first = renderPlayer({ localPlayEnabled: true, onOpenLocal });
    await settlePlayback();

    await act(async () => {
      video().dispatchEvent(new Event('error'));
    });

    const localAction = await screen.findByRole('button', { name: openLocalLabel('Dune') });
    expect(localAction).toHaveTextContent(OPEN_LOCAL_COPY);
    expect(onOpenLocal).not.toHaveBeenCalled();

    fireEvent.click(localAction);
    expect(onOpenLocal).toHaveBeenCalledTimes(1);

    first.unmount();
    renderPlayer({ localPlayEnabled: false, onOpenLocal });
    await settlePlayback();
    await act(async () => {
      video().dispatchEvent(new Event('error'));
    });
    expect(await screen.findByRole('alert')).toHaveTextContent(ERROR_COPY);
    expect(screen.queryByRole('button', { name: openLocalLabel('Dune') })).toBeNull();
    expect(onOpenLocal).toHaveBeenCalledTimes(1);
  });

  it('offers no automatic local fallback on failure', async () => {
    const onOpenLocal = vi.fn();
    renderPlayer({ localPlayEnabled: true, onOpenLocal });

    await act(async () => {
      video().dispatchEvent(new Event('error'));
    });

    await new Promise((resolve) => setTimeout(resolve, 30));
    expect(onOpenLocal).not.toHaveBeenCalled();
  });
});

describe('BrowserPlayer source lifecycle', () => {
  it('pauses and clears the outgoing source before attaching the incoming one', async () => {
    const { rerender } = renderPlayer();

    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    media.calls.length = 0;

    await act(async () => {
      rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    });
    await settlePlayback('/api/movies/2/stream');

    expect(media.calls).toEqual([
      'pause',
      'clear:src',
      'load',
      'src:/api/movies/2/stream',
      'load',
      'play',
    ]);
    expect(region('Heat')).toBeInTheDocument();
  });

  it('ignores stale play rejections from the replaced source', async () => {
    const play = media.deferNextPlay();
    const { rerender } = renderPlayer();
    await waitFor(() => expect(media.calls).toContain('play'));

    await act(async () => {
      rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    });
    await settlePlayback('/api/movies/2/stream');
    await act(async () => {
      play.reject(autoplayDenial());
    });

    await act(async () => {
      video(region('Heat')).dispatchEvent(new Event('playing'));
    });
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(screen.queryByText(ERROR_COPY)).toBeNull();
    expect(screen.queryByText(AUTOPLAY_BLOCKED_COPY)).toBeNull();
  });

  it('tears the player down on unmount', async () => {
    const { unmount } = renderPlayer();
    media.calls.length = 0;

    unmount();

    expect(media.calls).toEqual(['pause', 'clear:src', 'load']);
  });
});

describe('BrowserPlayer control bar composition', () => {
  it('shows current time with duration in one display and no separate duration display', async () => {
    renderPlayer();

    const timeDisplays = region().querySelectorAll('media-time-display');
    expect(timeDisplays).toHaveLength(1);
    expect(timeDisplays[0]).toHaveAttribute('showduration');
    expect(region().querySelector('media-duration-display')).toBeNull();

    const element = timeDisplays[0] as HTMLElement & { shadowRoot: ShadowRoot | null };
    element.setAttribute('mediaduration', '4625');
    element.setAttribute('mediacurrenttime', '12');

    const rendered = element.shadowRoot?.querySelector('slot')?.innerHTML ?? '';
    expect(rendered.replace(/&nbsp;|\u00a0/g, ' ')).toBe('0:12 / 1:17:05');
  });

  it('keeps exactly one in-bar play control and drops the duplicate Play action', () => {
    renderPlayer();

    const playControls = region().querySelectorAll('media-play-button');
    expect(playControls).toHaveLength(1);
    expect(controlBar().querySelectorAll('media-play-button')).toHaveLength(1);

    const named = screen
      .queryAllByRole('button')
      .filter((button) => button.getAttribute('aria-label') === playLabel('Dune'));
    expect(named).toHaveLength(0);
  });

  it('renders play, seek, combined time, volume, subtitles, settings and real fullscreen controls', () => {
    renderPlayer();

    const bar = controlBar();
    expect(bar.querySelectorAll('media-play-button')).toHaveLength(1);
    expect(bar.querySelectorAll('media-time-range')).toHaveLength(1);
    expect(bar.querySelectorAll('media-time-display')).toHaveLength(1);
    expect(bar.querySelectorAll('media-mute-button')).toHaveLength(1);
    expect(bar.querySelectorAll('media-volume-range')).toHaveLength(1);
    expect(bar.querySelectorAll('media-fullscreen-button')).toHaveLength(1);
    expect(within(region()).getByRole('button', { name: SUBTITLES_LABEL })).toBeInTheDocument();
    expect(within(region()).getByRole('button', { name: SETTINGS_LABEL })).toBeInTheDocument();
    expect(bar.querySelector('media-playback-rate-button')).toBeNull();
  });

  it('renders no subtitle select element', () => {
    renderPlayer();

    expect(region().querySelector('select')).toBeNull();
    expect(screen.queryByRole('combobox')).toBeNull();
  });
});

describe('BrowserPlayer control rows', () => {
  function rows(): HTMLElement[] {
    return Array.from(controlBar().querySelectorAll<HTMLElement>('[data-player-row]'));
  }

  function seekRow(): HTMLElement {
    const element = controlBar().querySelector<HTMLElement>('[data-player-row="seek"]');
    if (!element) throw new Error('expected a seek row inside the control bar');
    return element;
  }

  function controlRow(): HTMLElement {
    const element = controlBar().querySelector<HTMLElement>('[data-player-row="controls"]');
    if (!element) throw new Error('expected a control row inside the control bar');
    return element;
  }

  function group(name: 'primary' | 'secondary'): HTMLElement {
    const element = controlRow().querySelector<HTMLElement>(`[data-player-group="${name}"]`);
    if (!element) throw new Error(`expected the ${name} group inside the control row`);
    return element;
  }

  it('owns a seek row and a control row inside one bar that shows and hides them together', () => {
    renderPlayer();

    expect(rows().map((row) => row.dataset.playerRow)).toEqual(['seek', 'controls']);
    expect(rows().every((row) => !row.hasAttribute('hidden'))).toBe(true);
    expect(rows().every((row) => controlBar().contains(row))).toBe(true);

    const controller = region().querySelector('media-controller');
    expect(controller).not.toBeNull();
    controller?.setAttribute('userinactive', '');

    expect(rows()).toHaveLength(2);
    expect(rows().every((row) => !row.hasAttribute('hidden'))).toBe(true);
  });

  it('keeps the seek bar alone on the first row spanning the player', () => {
    renderPlayer();

    expect(seekRow().querySelectorAll('media-time-range')).toHaveLength(1);
    expect(
      seekRow().querySelectorAll(
        'media-play-button, media-time-display, media-mute-button, media-volume-range, media-fullscreen-button',
      ),
    ).toHaveLength(0);
  });

  it('groups play, mute with volume and time on the left and CC, gear and fullscreen on the right', () => {
    renderPlayer();

    const primary = group('primary');
    const secondary = group('secondary');
    expect(primary.querySelectorAll('media-play-button')).toHaveLength(1);
    expect(primary.querySelectorAll('media-mute-button')).toHaveLength(1);
    expect(primary.querySelectorAll('media-volume-range')).toHaveLength(1);
    expect(primary.querySelectorAll('media-time-display')).toHaveLength(1);
    expect(secondary.contains(ccTrigger())).toBe(true);
    expect(secondary.contains(gearTrigger())).toBe(true);
    expect(secondary.querySelectorAll('media-fullscreen-button')).toHaveLength(1);

    const volume = primary.querySelector('[data-player-volume]');
    expect(volume?.querySelectorAll('media-mute-button, media-volume-range')).toHaveLength(2);
  });

  it('keeps no boost slider, readout, pending sentence or reset in the bar', () => {
    audio = installAudioStubs();
    renderPlayer();

    const bar = controlBar();
    expect(bar.querySelector('input[data-boost-range]')).toBeNull();
    expect(bar.querySelector('[data-reset-boost]')).toBeNull();
    expect(within(bar).queryByText(VOLUME_BOOST_LABEL)).toBeNull();
    expect(within(bar).queryByText(RESET_BOOST_COPY)).toBeNull();
    expect(within(bar).queryByText(`200${BOOST_VALUE_SUFFIX}`)).toBeNull();
    expect(audio.contexts).toHaveLength(0);
  });
});

describe('BrowserPlayer panels and player fit', () => {
  it('owns the CC panel and the settings menu inside the player frame with the controls', async () => {
    renderPlayer();
    const frame = region().querySelector('.browser-player-frame');

    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    expect(frame?.contains(controlBar())).toBe(true);
    expect(frame?.contains(surface)).toBe(true);
    expect(surface.closest('[noautohide]')).not.toBeNull();

    await openSettings();
    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));
    expect(settingsMenu().closest('.browser-player-surfaces')).not.toBeNull();
    expect(controlBar().closest('.browser-player-surfaces')).toBeNull();
    expect(frame?.contains(settingsMenu())).toBe(true);
  });

  it('keeps both surfaces interactive after the controls auto-hide and in fullscreen', async () => {
    renderPlayer();
    const controller = region().querySelector('media-controller');
    const surfaces = region().querySelector('.browser-player-surfaces');
    expect(surfaces?.hasAttribute('noautohide')).toBe(true);

    controller?.setAttribute('userinactive', '');
    await openSettings();
    controller?.setAttribute('userinactive', '');

    const menu = await openSettingsSection(new RegExp(SPEED_LABEL));
    expect(settingsEntries(menu)).toHaveLength(7);

    const descriptor = Object.getOwnPropertyDescriptor(document, 'fullscreenElement');
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => region(),
    });
    fireEvent(document, new Event('fullscreenchange'));

    fireEvent.click(settingsEntries(menu)[4]);
    await waitFor(() => expect(video().playbackRate).toBe(1.5));

    if (descriptor) Object.defineProperty(document, 'fullscreenElement', descriptor);
  });

  it('closes the settings menu on Escape and on an outside pointerdown', async () => {
    renderPlayer();
    await openSettings();

    fireEvent.keyDown(settingsMenu(), { key: 'Escape' });
    await waitFor(() => expect(settingsPending()).toBe(true));

    await openSettings();
    const destination = document.createElement('a');
    destination.href = '#elsewhere';
    destination.textContent = 'elsewhere';
    document.body.append(destination);
    fireEvent.pointerDown(destination);

    await waitFor(() => expect(settingsPending()).toBe(true));
    destination.remove();
  });

  it('keeps subtitles present during auto-hide and while the bar shows', async () => {
    const cues = installCueTracks();
    server.use(
      http.get('*/api/movies/:id/subtitles', () =>
        HttpResponse.json([{ id: 'f8a2c1', label: 'English', language: 'en', isDefault: true }], {
          status: 200,
        }),
      ),
    );
    renderPlayer();
    await selectTrack('English');
    await act(async () => {
      video().currentTime = 1.5;
      video().dispatchEvent(new Event('timeupdate'));
    });

    const controller = region().querySelector('media-controller');
    expect(liveOverlay()).not.toBeNull();
    controller?.setAttribute('userinactive', '');
    expect(liveOverlay()).not.toBeNull();
    expect(liveOverlay()?.closest('[noautohide]')).not.toBeNull();

    fireEvent.click(gearTrigger());
    await waitFor(() => expect(settingsPending()).toBe(false));
    expect(liveOverlay()).not.toBeNull();

    cues.restore();
  });

  function mockFrameRect(rect: Partial<DOMRect>): void {
    vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockReturnValue({
      width: 1280,
      height: 720,
      top: 0,
      bottom: 720,
      left: 0,
      right: 1280,
      x: 0,
      y: 0,
      toJSON: () => ({}),
      ...rect,
    } as DOMRect);
  }

  function stubScrollIntoView(): ReturnType<typeof vi.fn> {
    const scrollIntoView = vi.fn();
    Object.defineProperty(HTMLElement.prototype, 'scrollIntoView', {
      configurable: true,
      writable: true,
      value: scrollIntoView,
    });
    return scrollIntoView;
  }

  it('brings the player fully into view on a windowed open when any part is out of view', () => {
    const scrollIntoView = stubScrollIntoView();
    mockFrameRect({ top: 900, bottom: 1620, y: 900 });

    renderPlayer();

    expect(scrollIntoView).toHaveBeenCalledTimes(1);
    expect(scrollIntoView).toHaveBeenCalledWith({ block: 'nearest', behavior: 'auto' });
    Reflect.deleteProperty(HTMLElement.prototype, 'scrollIntoView');
  });

  it('leaves a player that is already fully in view alone', () => {
    const scrollIntoView = stubScrollIntoView();
    mockFrameRect({ top: 20, bottom: 740, y: 20 });

    renderPlayer();

    expect(scrollIntoView).not.toHaveBeenCalled();
    Reflect.deleteProperty(HTMLElement.prototype, 'scrollIntoView');
  });

  it('does not reveal the player on a fullscreen open', () => {
    const scrollIntoView = stubScrollIntoView();
    mockFrameRect({ top: 900, bottom: 1620, y: 900 });
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => region(),
    });

    renderPlayer();

    expect(scrollIntoView).not.toHaveBeenCalled();
    Reflect.deleteProperty(HTMLElement.prototype, 'scrollIntoView');
  });
});

describe('BrowserPlayer settings menu options', () => {
  function checkedEntry(menu: HTMLElement): HTMLElement | undefined {
    return settingsEntries(menu).find((entry) => entry.getAttribute('aria-checked') === 'true');
  }

  it('shows Playback speed and Volume boost with their current values and acquires nothing', async () => {
    audio = installAudioStubs();
    renderPlayer();

    const menu = await openSettings();
    const items = within(menu).getAllByRole('menuitem');
    expect(items).toHaveLength(2);
    expect(items[0].textContent).toContain(SPEED_LABEL);
    expect(items[0].textContent).toContain('1x (Normal)');
    expect(items[1].textContent).toContain(VOLUME_BOOST_LABEL);
    expect(items[1].textContent).toContain('Off');
    expect(audio.contexts).toHaveLength(0);
    expect(audio.sources).toHaveLength(0);
  });

  it('offers the seven volume boost values with Off checked', async () => {
    audio = installAudioStubs();
    renderPlayer();

    const menu = await openSettingsSection(new RegExp(VOLUME_BOOST_LABEL));

    expect(settingsEntries(menu).map((entry) => entry.textContent)).toEqual([
      'Off (100%)',
      '125%',
      '150%',
      '175%',
      '200%',
      '250%',
      '300%',
    ]);
    expect(checkedEntry(menu)?.textContent).toBe('Off (100%)');
    expect(audio.contexts).toHaveLength(0);
  });

  it('checks the chosen boost and shows the value on the parent item', async () => {
    audio = installAudioStubs();
    renderPlayer();

    const menu = await openSettingsSection(new RegExp(VOLUME_BOOST_LABEL));
    fireEvent.click(settingsEntries(menu)[2]);
    await waitFor(() => expect(audio.contexts[0]?.gains[0].gain.value).toBe(1.5));

    const reopened = await openSettings();
    expect(within(reopened).getAllByRole('menuitem')[1].textContent).toContain('150%');

    fireEvent.click(within(reopened).getAllByRole('menuitem')[1]);
    await waitFor(() => expect(settingsEntries(reopened)).toHaveLength(7));
    expect(checkedEntry(reopened)?.textContent).toBe('150%');
  });

  it('keeps the seven speed choices with their current value and checked state', async () => {
    renderPlayer();
    await setLiveRate(1.75);

    const menu = await openSettingsSection(new RegExp(SPEED_LABEL));
    expect(settingsEntries(menu).map((entry) => entry.textContent)).toEqual([
      '0.5x',
      '0.75x',
      '1x (Normal)',
      '1.25x',
      '1.5x',
      '1.75x',
      '2x',
    ]);
    expect(checkedEntry(menu)?.textContent).toBe('1.75x');

    fireEvent.click(settingsEntries(menu)[4]);
    await waitFor(() => expect(video().playbackRate).toBe(1.5));
    const reopened = await openSettingsSection(new RegExp(SPEED_LABEL));
    expect(checkedEntry(reopened)?.textContent).toBe('1.5x');
  });

  it('hides Volume boost when the stream fails the eligibility check', async () => {
    renderPlayer({ streamUrl: UNVERIFIED_MATCHING_STREAM });

    const menu = await openSettings();
    expect(within(menu).getAllByRole('menuitem')).toHaveLength(1);
    expect(menu.textContent).not.toContain(VOLUME_BOOST_LABEL);
  });

  it('hides Volume boost when Web Audio is unavailable', async () => {
    vi.stubGlobal('AudioContext', undefined);
    renderPlayer();

    const menu = await openSettings();
    expect(within(menu).getAllByRole('menuitem')).toHaveLength(1);
    expect(menu.textContent).not.toContain(VOLUME_BOOST_LABEL);

    vi.unstubAllGlobals();
  });
});

describe('BrowserPlayer settings keyboard ownership', () => {
  function muteButton(): HTMLElement {
    const element = region().querySelector<HTMLElement>('media-mute-button');
    if (!element) throw new Error('expected a mute button inside the player region');
    return element;
  }

  function focusWithin(host: HTMLElement | null): boolean {
    if (!host) return false;
    return document.activeElement === host || Boolean(host.shadowRoot?.activeElement);
  }

  it('keeps focus inside the open settings menu while tabbing', async () => {
    renderPlayer();
    const menu = await openSettings();
    const items = within(menu).getAllByRole('menuitem');
    const last = items[items.length - 1];

    last.focus();
    fireEvent.keyDown(last, { key: 'Tab' });

    expect(document.activeElement).toBe(items[0]);
    expect(menu.contains(document.activeElement)).toBe(true);
  });

  it('keeps focus inside the open CC panel while tabbing', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    const close = within(surface).getByRole('button', { name: CLOSE_SUBTITLES_PANEL_LABEL });

    close.focus();
    fireEvent.keyDown(close, { key: 'Tab' });

    expect(surface.contains(document.activeElement)).toBe(true);
  });

  it('closes the settings menu with Escape and returns focus to the gear trigger', async () => {
    renderPlayer();
    const menu = await openSettingsSection(new RegExp(SPEED_LABEL));
    const item = settingsEntries(menu)[3];

    item.focus();
    fireEvent.keyDown(item, { key: 'Escape' });

    await waitFor(() => expect(settingsPending()).toBe(true));
    expect(gearTrigger()).toHaveFocus();
  });

  it('falls back to the player when the trigger is no longer mounted', async () => {
    renderPlayer();
    await openSettings();
    gearTrigger().remove();

    fireEvent.keyDown(settingsMenu(), { key: 'Escape' });

    await waitFor(() => expect(settingsPending()).toBe(true));
    expect(region()).toHaveFocus();
  });

  it('re-shows the controls when a focused control would be lost to auto-hide', async () => {
    renderPlayer();
    const controller = region().querySelector('media-controller');
    const play = playControl();

    controller?.setAttribute('keyboardcontrol', '');
    play.focus();
    controller?.setAttribute('userinactive', '');

    await waitFor(() => expect(controller?.hasAttribute('userinactive')).toBe(false));
    expect(play).toHaveFocus();
  });

  it('lets the controls auto-hide after the subtitles button is used with a mouse', async () => {
    renderPlayer();
    const controller = region().querySelector('media-controller');

    fireEvent.click(ccTrigger());
    await openPanel();
    fireEvent.click(ccTrigger());
    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));
    expect(ccTrigger()).toHaveFocus();

    controller?.setAttribute('userinactive', '');

    await act(async () => {});
    expect(controller?.hasAttribute('userinactive')).toBe(true);
  });

  it('lets the controls auto-hide after the options button is used with a mouse', async () => {
    renderPlayer();
    const controller = region().querySelector('media-controller');

    fireEvent.click(gearTrigger());
    await openSettings();
    fireEvent.click(gearTrigger());
    await waitFor(() => expect(gearTrigger()).toHaveAttribute('aria-expanded', 'false'));
    expect(gearTrigger()).toHaveFocus();

    controller?.setAttribute('userinactive', '');

    await act(async () => {});
    expect(controller?.hasAttribute('userinactive')).toBe(true);
  });

  it('hands focus from a width-hidden volume slider to mute', async () => {
    renderPlayer();
    const range = region().querySelector<HTMLElement>('media-volume-range');
    const input = range?.shadowRoot?.querySelector<HTMLElement>('input');
    expect(input).toBeTruthy();

    input?.focus();
    expect(document.activeElement).toBe(range);

    vi.spyOn(video(), 'getBoundingClientRect').mockReturnValue({
      width: 320,
      height: 180,
      top: 0,
      bottom: 180,
      left: 0,
      right: 320,
      x: 0,
      y: 0,
      toJSON: () => ({}),
    } as DOMRect);
    fireEvent(window, new Event('resize'));

    await waitFor(() => expect(focusWithin(muteButton())).toBe(true));
    expect(focusWithin(range)).toBe(false);
  });

  it('keeps both menus operable after auto-hide and in fullscreen', async () => {
    renderPlayer();
    const controller = region().querySelector('media-controller');
    controller?.setAttribute('userinactive', '');

    const menu = await openSettingsSection(new RegExp(SPEED_LABEL));
    fireEvent.click(settingsEntries(menu)[3]);
    await waitFor(() => expect(video().playbackRate).toBe(1.25));

    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    expect(surface).toBeInTheDocument();

    fireEvent.keyDown(surface, { key: 'Escape' });
    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));
    expect(ccTrigger()).toHaveFocus();
  });
});

describe('BrowserPlayer video click arbitration', () => {
  const arbitration = CLICK_ARBITRATION_MS;

  async function playingPlayer(): Promise<void> {
    renderPlayer();
    await settlePlayback();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    media.calls.length = 0;
  }

  function requestFullscreen(): ReturnType<typeof vi.fn> {
    const spy = vi.fn().mockResolvedValue(undefined);
    HTMLElement.prototype.requestFullscreen = spy;
    return spy;
  }

  async function advance(ms: number): Promise<void> {
    await act(async () => {
      vi.advanceTimersByTime(ms);
    });
  }

  it('turns a single video click into exactly one play or pause action', async () => {
    await playingPlayer();
    vi.useFakeTimers();

    fireEvent.click(video());
    expect(media.calls).toEqual([]);

    await advance(arbitration);
    expect(media.calls).toEqual(['pause']);

    vi.useRealTimers();
  });

  it('toggles fullscreen on a double click and never toggles playback', async () => {
    const fullscreen = requestFullscreen();
    await playingPlayer();
    vi.useFakeTimers();

    fireEvent.click(video());
    fireEvent.click(video());
    fireEvent.doubleClick(video());
    await advance(arbitration * 2);

    expect(media.calls).toEqual([]);
    expect(fullscreen).toHaveBeenCalledTimes(1);

    vi.useRealTimers();
  });

  it('leaves no pending toggle after a third click in the same sequence', async () => {
    const fullscreen = requestFullscreen();
    await playingPlayer();
    vi.useFakeTimers();

    fireEvent.click(video(), { detail: 1 });
    fireEvent.click(video(), { detail: 2 });
    fireEvent.doubleClick(video(), { detail: 2 });
    fireEvent(document, new Event('fullscreenchange'));
    fireEvent.click(video(), { detail: 3 });
    await advance(arbitration * 2);

    expect(media.calls).toEqual([]);
    expect(fullscreen).toHaveBeenCalledTimes(1);

    vi.useRealTimers();
  });

  it('cancels a pending click on a fullscreen change, a context menu and unmount', async () => {
    await playingPlayer();
    vi.useFakeTimers();

    fireEvent.click(video());
    fireEvent(document, new Event('fullscreenchange'));
    await advance(arbitration * 2);
    expect(media.calls).toEqual([]);

    fireEvent.click(video());
    fireEvent.contextMenu(video());
    await advance(arbitration * 2);
    expect(media.calls).toEqual([]);

    vi.useRealTimers();
  });

  it('cancels a pending click when the seek bar or an open surface takes ownership', async () => {
    await playingPlayer();
    vi.useFakeTimers();

    fireEvent.click(video());
    fireEvent.pointerDown(controlBar().querySelector('media-time-range') as HTMLElement);
    await advance(arbitration * 2);
    expect(media.calls).toEqual([]);

    fireEvent.click(video());
    fireEvent.click(gearTrigger());
    await advance(arbitration * 2);
    expect(media.calls).toEqual([]);

    vi.useRealTimers();
  });

  it('cancels a pending click on a movie change and on unmount', async () => {
    const view = renderPlayer();
    await settlePlayback();
    media.calls.length = 0;
    vi.useFakeTimers();

    fireEvent.click(video());
    await act(async () => {
      view.rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    });
    const beforeMovieChange = media.calls.length;
    await advance(arbitration * 2);
    expect(media.calls.slice(beforeMovieChange).filter((call) => call === 'pause')).toEqual([]);

    fireEvent.click(video(region('Heat')));
    view.unmount();
    const beforeUnmount = media.calls.length;
    await advance(arbitration * 2);
    expect(media.calls.slice(beforeUnmount).filter((call) => call === 'pause')).toEqual([]);

    vi.useRealTimers();
  });

  it('adds no double-click action to the control bar, the menus or the CC panel', async () => {
    const fullscreen = requestFullscreen();
    await playingPlayer();

    fireEvent.doubleClick(controlBar());
    fireEvent.doubleClick(playControl());
    fireEvent.doubleClick(ccTrigger());
    fireEvent.doubleClick(settingsMenu());

    expect(fullscreen).not.toHaveBeenCalled();
    expect(media.calls).toEqual([]);
  });

  it('recognizes no custom touch gesture on the video surface', async () => {
    await playingPlayer();
    vi.useFakeTimers();

    fireEvent.pointerDown(video(), { pointerType: 'touch' });
    fireEvent.pointerDown(video(), { pointerType: 'touch' });
    await advance(arbitration * 2);

    expect(media.calls).toEqual([]);

    vi.useRealTimers();
  });

  it('shows media-chrome preview time under the seek pointer', async () => {
    renderPlayer();
    await settlePlayback();
    media.setSeekable(video(), [[0, 600]]);
    await act(async () => {});

    const range = controlBar().querySelector('media-time-range') as HTMLElement & {
      shadowRoot: ShadowRoot | null;
    };
    expect(range.shadowRoot?.querySelector('media-preview-time-display')).not.toBeNull();

    expect(range.shadowRoot?.querySelector('media-preview-time-display')).not.toBeNull();
    expect(range.shadowRoot?.querySelector('#preview-rail')).not.toBeNull();

    video().currentTime = 30;
    fireEvent.pointerMove(range, { clientX: 120, clientY: 5 });
    fireEvent.pointerMove(range, { clientX: 200, clientY: 5 });

    expect(video().currentTime).toBe(30);
  });

  it('leaves the arrow keys to a focused slider or an open menu and seeks otherwise', async () => {
    renderPlayer();
    await settlePlayback();
    media.setSeekable(video(), [[0, 100]]);

    region().focus();
    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(10);

    const range = region().querySelector<HTMLElement>('media-volume-range');
    const input = range?.shadowRoot?.querySelector<HTMLElement>('input');
    input?.focus();
    fireEvent.keyDown(input as HTMLElement, { key: 'ArrowRight' });
    expect(video().currentTime).toBe(10);

    const menu = await openSettingsSection(new RegExp(SPEED_LABEL));
    const item = settingsEntries(menu)[0];
    item.focus();
    fireEvent.keyDown(item, { key: 'ArrowRight' });
    expect(video().currentTime).toBe(10);
  });

  it('disables the media-chrome gesture receiver so arbitration owns video clicks', () => {
    renderPlayer();

    const controller = region().querySelector('media-controller');
    expect(controller?.hasAttribute('gesturesdisabled')).toBe(true);
  });
});

describe('BrowserPlayer surfaces layout contract', () => {
  const REM_PX = 16;
  const SMOKE_BAR_TOP_PX = 100;
  const MIN_BAR_GAP_PX = 8;
  const surfacesCss = readFileSync(
    join(process.cwd(), 'src/features/playback/BrowserPlayer.css'),
    'utf8',
  );

  function ruleBody(selector: string): string {
    const start = surfacesCss.indexOf(`${selector} {`);
    if (start < 0) throw new Error(`expected a ${selector} rule`);
    const open = surfacesCss.indexOf('{', start);
    const close = surfacesCss.indexOf('}', open);
    if (open < 0 || close < 0) throw new Error(`expected a closed ${selector} rule`);
    return surfacesCss.slice(open + 1, close);
  }

  function bottomOffsetPx(): number {
    const body = ruleBody('.browser-player-frame');
    const marker = '--browser-player-surfaces-bottom:';
    const markerStart = body.indexOf(marker);
    if (markerStart < 0) throw new Error('expected a shared surfaces bottom offset');
    const value = body.slice(markerStart + marker.length).trim();
    const rem = Number.parseFloat(value);
    if (Number.isNaN(rem) || !value.startsWith(`${rem}rem`))
      throw new Error('expected a rem offset');
    return rem * REM_PX;
  }

  it('holds both surfaces above the control bar on one shared offset', () => {
    // arrange
    const minimum = SMOKE_BAR_TOP_PX + MIN_BAR_GAP_PX;

    // act
    const offset = bottomOffsetPx();

    // assert
    expect(offset).toBeGreaterThanOrEqual(minimum);
    expect(ruleBody('.browser-player-menu')).toContain(
      'bottom: var(--browser-player-surfaces-bottom)',
    );
    expect(ruleBody('.subtitle-panel')).toContain('bottom: var(--browser-player-surfaces-bottom)');
  });

  it('caps both surfaces to the space above the bar so neither reaches the player top', () => {
    // arrange
    const heightCap = 'max-height: min(16rem, calc(100% - var(--browser-player-surfaces-bottom)';
    const panelCap = 'max-height: min(18rem, calc(100% - var(--browser-player-surfaces-bottom)';

    // act
    const menu = ruleBody('.browser-player-menu');
    const panel = ruleBody('.subtitle-panel');

    // assert
    expect(menu).toContain(heightCap);
    expect(panel).toContain(panelCap);
  });

  it('raises captions above the control bar while it shows', () => {
    // arrange
    const selector = '.browser-player-surfaces .caption-overlay';

    // act
    const body = ruleBody(selector);

    // assert
    expect(body).toContain('bottom: var(--browser-player-surfaces-bottom)');
  });

  it('drops captions back to the bottom edge once the control bar auto-hides', () => {
    // arrange
    const hiddenBarRule =
      /\.browser-player-frame:has\(media-controller\[userinactive\]\)\s+\.browser-player-surfaces\s+\.caption-overlay\s*\{\s*bottom: var\(--lamu-space-4, 1rem\);\s*\}/;

    // act
    const matched = hiddenBarRule.test(surfacesCss);

    // assert
    expect(matched).toBe(true);
  });
});

describe('BrowserPlayer seeking', () => {
  it('ignores seeks until valid seekable bounds exist', async () => {
    renderPlayer();
    await settlePlayback();

    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(0);
    expect(screen.queryByRole('alert')).toBeNull();
    expect(media.calls.filter((call) => call === 'play')).toHaveLength(1);

    media.setSeekable(video(), []);
    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(0);
  });

  it('seeks by ten seconds and clamps to the seekable bounds', async () => {
    renderPlayer();
    media.setSeekable(video(), [[0, 100]]);

    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(10);
    fireEvent.keyDown(region(), { key: 'ArrowLeft' });
    expect(video().currentTime).toBe(0);
    fireEvent.keyDown(region(), { key: 'ArrowLeft' });
    expect(video().currentTime).toBe(0);

    video().currentTime = 95;
    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(100);

    media.setSeekable(video(), [[5, 12]]);
    video().currentTime = 11;
    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(12);
  });

  it('seeks within the range containing the playhead or clamps to the nearest range edge', async () => {
    renderPlayer();
    media.setSeekable(video(), [
      [0, 10],
      [30, 120],
    ]);

    video().currentTime = 40;
    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(50);

    video().currentTime = 115;
    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(120);

    video().currentTime = 35;
    fireEvent.keyDown(region(), { key: 'ArrowLeft' });
    expect(video().currentTime).toBe(30);

    video().currentTime = 5;
    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(10);
  });
});

describe('BrowserPlayer keyboard scope', () => {
  it('toggles playback once for Space and K with region focus and prevents scrolling', async () => {
    renderPlayer();
    await settlePlayback();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    media.calls.length = 0;

    expect(fireEvent.keyDown(region(), { key: ' ' })).toBe(false);
    await waitFor(() => expect(media.calls).toEqual(['pause']));

    media.calls.length = 0;
    fireEvent.keyDown(region(), { key: 'k' });
    await waitFor(() => expect(media.calls).toEqual(['play']));
  });

  it('toggles exactly once when Space is pressed on a focused control', async () => {
    renderPlayer();
    await settlePlayback();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    media.calls.length = 0;

    const playButton = region().querySelector('media-play-button') as HTMLElement;
    playButton.focus();
    playButton.dispatchEvent(new KeyboardEvent('keydown', { key: ' ', bubbles: true }));
    playButton.dispatchEvent(new KeyboardEvent('keyup', { key: ' ', bubbles: true }));

    await waitFor(() => expect(media.calls).toEqual(['pause']));
  });

  it('toggles exactly once when K is pressed on a focused control', async () => {
    renderPlayer();
    await settlePlayback();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    media.calls.length = 0;

    const playButton = region().querySelector('media-play-button') as HTMLElement;
    playButton.focus();
    playButton.dispatchEvent(new KeyboardEvent('keydown', { key: 'k', bubbles: true }));

    await waitFor(() => expect(media.calls).toEqual(['pause']));
  });

  it('mutes with M and toggles fullscreen with F and Escape', async () => {
    const requestFullscreen = vi.fn().mockResolvedValue(undefined);
    const exitFullscreen = vi.fn().mockResolvedValue(undefined);
    const fullscreenDescriptor = Object.getOwnPropertyDescriptor(document, 'fullscreenElement');
    HTMLElement.prototype.requestFullscreen = requestFullscreen;
    Object.defineProperty(document, 'exitFullscreen', {
      configurable: true,
      value: exitFullscreen,
    });
    Object.defineProperty(document, 'fullscreenElement', { configurable: true, get: () => null });

    renderPlayer();
    fireEvent.keyDown(region(), { key: 'm' });
    expect(video().muted).toBe(true);
    fireEvent.keyDown(region(), { key: 'm' });
    expect(video().muted).toBe(false);

    fireEvent.keyDown(region(), { key: 'f' });
    expect(requestFullscreen).toHaveBeenCalledTimes(1);

    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => region(),
    });
    fireEvent.keyDown(region(), { key: 'f' });
    expect(exitFullscreen).toHaveBeenCalledTimes(1);

    fireEvent.keyDown(region(), { key: 'Escape' });
    expect(exitFullscreen).toHaveBeenCalledTimes(2);

    if (fullscreenDescriptor) {
      Object.defineProperty(document, 'fullscreenElement', fullscreenDescriptor);
    } else {
      Reflect.deleteProperty(document, 'fullscreenElement');
    }
  });

  it('cycles no ad-hoc rate control in the bar while the settings trigger owns speed', () => {
    renderPlayer();

    expect(region().querySelector('media-playback-rate-button')).toBeNull();
    expect(video().playbackRate).toBe(1);
    expect(within(region()).getByRole('button', { name: SETTINGS_LABEL })).toBeInTheDocument();
  });

  it('ignores shortcuts from editable fields, dialogs and outside the player', async () => {
    renderPlayer();
    await settlePlayback();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    media.calls.length = 0;

    const input = document.createElement('input');
    document.body.append(input);
    fireEvent.keyDown(input, { key: ' ', bubbles: true });

    const dialog = document.createElement('div');
    dialog.setAttribute('role', 'dialog');
    const dialogButton = document.createElement('button');
    dialog.append(dialogButton);
    document.body.append(dialog);
    fireEvent.keyDown(dialogButton, { key: ' ' });
    fireEvent.keyDown(dialogButton, { key: 'm' });

    fireEvent.keyDown(document.body, { key: ' ' });
    fireEvent.keyDown(window, { key: 'k' });

    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(media.calls).toEqual([]);
    expect(video().muted).toBe(false);

    input.remove();
    dialog.remove();
  });
});

describe('BrowserPlayer terminal states', () => {
  it('announces the ended state politely and offers replay from the beginning', async () => {
    renderPlayer();
    await settlePlayback();

    await act(async () => {
      video().dispatchEvent(new Event('ended'));
    });
    expect(screen.getByText(ENDED_ANNOUNCEMENT)).toBeInTheDocument();
    media.calls.length = 0;

    fireEvent.keyDown(region(), { key: 'k' });
    await waitFor(() => expect(media.calls).toContain('play'));
    expect(video().currentTime).toBe(0);
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('exposes a single in-bar play control and no separate labelled Play action', async () => {
    renderPlayer();
    expect(region().querySelectorAll('media-play-button')).toHaveLength(1);
    expect(within(region()).queryByRole('button', { name: playLabel('Dune') })).toBeNull();
  });
});

describe('BrowserPlayer CC panel', () => {
  it('keeps the CC trigger visible when the movie serves no local tracks', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json([], { status: 200 })),
    );
    renderPlayer();

    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(ccTrigger());

    const surface = await openPanel();
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(within(surface).getByRole('tablist')).toBeInTheDocument();
    expect(screen.queryByRole('radiogroup')).toBeNull();
  });

  it('keeps the CC trigger visible and polite when the track list fails', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => new HttpResponse(null, { status: 500 })),
    );
    renderPlayer();

    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    const failure = await within(surface).findByText(SUBTITLES_UNAVAILABLE_COPY);
    expect(failure.closest('[role="status"]')).not.toBeNull();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(ccTrigger()).toBeInTheDocument();
  });

  it('opens a non-modal labelled panel with the Subtitles tab active and never a dialog', async () => {
    renderPlayer();

    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    expect(screen.queryByRole('dialog')).toBeNull();
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(ccTrigger()).toHaveAttribute('aria-controls', panelId());

    const tabs = within(surface).getAllByRole('tab');
    expect(tabs.map((tab) => tab.textContent)).toEqual([SUBTITLES_LABEL, SUBTITLES_OPTIONS_LABEL]);
    expect(within(surface).getByRole('tab', { name: SUBTITLES_LABEL })).toHaveAttribute(
      'aria-selected',
      'true',
    );
    expect(within(surface).getByRole('tabpanel')).toBeInTheDocument();
  });

  it('renders the CC trigger text from the approved copy module', () => {
    renderPlayer();

    expect(ccTrigger()).toHaveTextContent(SUBTITLES_TRIGGER_COPY);
  });

  it('keeps both tabs wired to existing panels in either tab state', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    const controlsResolve = () =>
      within(surface)
        .getAllByRole('tab')
        .every(
          (tab) =>
            surface.ownerDocument.getElementById(tab.getAttribute('aria-controls') ?? '') !== null,
        );
    expect(controlsResolve()).toBe(true);

    fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL }));
    expect(controlsResolve()).toBe(true);
    expect(within(surface).getAllByRole('tabpanel')).toHaveLength(1);
  });

  it('renders the populated Options tab instead of the empty-shell placeholder', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL }));

    expect(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL })).toHaveAttribute(
      'aria-selected',
      'true',
    );
    expect(within(surface).queryByText(SUBTITLES_OPTIONS_EMPTY_COPY)).toBeNull();
    expect(within(surface).getByText(SUBTITLE_DELAY_LABEL)).toBeInTheDocument();
    expect(within(surface).getByText(SUBTITLE_PREVIEW_SAMPLE_COPY)).toBeInTheDocument();
    expect(within(surface).queryByRole('radiogroup')).toBeNull();
    expect(within(surface).queryByRole('switch')).toBeNull();
  });

  it('closes through the labelled close control and returns to collapsed state', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    fireEvent.click(within(surface).getByRole('button', { name: CLOSE_SUBTITLES_PANEL_LABEL }));

    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));
    expect(screen.queryByRole('tablist')).toBeNull();
  });

  it('toggles the panel from the CC trigger and returns to the Subtitles tab each open', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL }));

    fireEvent.click(ccTrigger());
    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));

    fireEvent.click(ccTrigger());
    const reopened = await openPanel();
    expect(within(reopened).getByRole('tab', { name: SUBTITLES_LABEL })).toHaveAttribute(
      'aria-selected',
      'true',
    );
  });

  it('keeps the playback failure alert distinct from the polite subtitle status', async () => {
    renderPlayer();
    await settlePlayback();

    await act(async () => {
      video().dispatchEvent(new Event('error'));
    });

    expect(await screen.findByRole('alert')).toHaveTextContent(ERROR_COPY);
    expect(ccTrigger()).toBeInTheDocument();
    expect(screen.queryByText(SUBTITLES_UNAVAILABLE_COPY)).toBeNull();
  });
});

describe('BrowserPlayer gear speed menu', () => {
  it('offers exactly the seven quarter-step speeds with normal labelled once', async () => {
    renderPlayer();
    await openGear();

    expect(speedLabels()).toEqual(['0.5x', '0.75x', '1x (Normal)', '1.25x', '1.5x', '1.75x', '2x']);
  });

  it('keeps the open speed menu exempt from controller autohide', async () => {
    renderPlayer();
    await openGear();

    expect(speedMenu().closest('[noautohide]')).not.toBeNull();
  });

  it('opens the speed menu from the gear trigger and closes it again', async () => {
    renderPlayer();

    expect(gearTrigger()).toHaveAttribute('aria-label', SETTINGS_LABEL);
    expect(speedMenu().hasAttribute('hidden')).toBe(true);

    await openGear();
    expect(gearTrigger()).toHaveAttribute('aria-expanded', 'true');

    fireEvent.click(gearTrigger());
    await waitFor(() => expect(speedMenu().hasAttribute('hidden')).toBe(true));
    expect(gearTrigger()).toHaveAttribute('aria-expanded', 'false');
  });

  it('checks the speed matching the live media rate and changes playback rate', async () => {
    renderPlayer();
    await openGear();

    expect(checkedSpeed()).toBe('1x (Normal)');

    fireEvent.click(speedOptions()[4]);
    await waitFor(() => expect(video().playbackRate).toBe(1.5));
    await openGear();
    expect(checkedSpeed()).toBe('1.5x');

    fireEvent.click(speedOptions()[0]);
    await waitFor(() => expect(video().playbackRate).toBe(0.5));
    await openGear();
    expect(checkedSpeed()).toBe('0.5x');
  });

  it('follows rate changes from outside the menu without resetting to 1x', async () => {
    renderPlayer();
    await openGear();

    await setLiveRate(0.75);
    expect(checkedSpeed()).toBe('0.75x');

    await setLiveRate(2);
    expect(checkedSpeed()).toBe('2x');
    expect(video().playbackRate).toBe(2);
    expect(checkedSpeed()).not.toBe('1x (Normal)');
  });

  it('resynchronizes the checked speed after a movie change', async () => {
    const { rerender } = renderPlayer({ movieId: 1 });
    await setLiveRate(1.75);
    await openGear();
    expect(checkedSpeed()).toBe('1.75x');

    await act(async () => {
      rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    });

    await openGear('Heat');
    const liveRate = video(region('Heat')).playbackRate;
    expect(checkedSpeed('Heat')).toBe(playbackRateLabel(liveRate));
  });

  it('keeps no saved speed preference and no forced reset beyond live state', async () => {
    renderPlayer();
    await openGear();
    fireEvent.click(speedOptions()[5]);
    await waitFor(() => expect(video().playbackRate).toBe(1.75));
    await waitFor(() => expect(speedMenu().hasAttribute('hidden')).toBe(true));

    await setLiveRate(1);
    await openGear();

    expect(checkedSpeed()).toBe('1x (Normal)');
    expect(video().playbackRate).toBe(1);
    expect(window.localStorage.getItem('playbackRate')).toBeNull();
    expect(window.sessionStorage.length).toBe(0);
  });

  it('closes the CC panel when the gear opens and closes the gear when CC opens', async () => {
    renderPlayer();

    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    expect(surface).toBeInTheDocument();

    await openGear();
    expect(screen.queryByRole('tablist')).toBeNull();
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false');

    fireEvent.click(ccTrigger());
    const reopened = await openPanel();
    expect(reopened).toBeInTheDocument();
    await waitFor(() => expect(speedMenu().hasAttribute('hidden')).toBe(true));
    expect(gearTrigger()).toHaveAttribute('aria-expanded', 'false');
  });
});

describe('BrowserPlayer focus and dismissal', () => {
  it('moves focus into the panel when the CC trigger opens it', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());

    const surface = await openPanel();
    const activeTab = within(surface).getByRole('tab', { name: SUBTITLES_LABEL });
    await waitFor(() => expect(activeTab).toHaveFocus());
  });

  it('closes on Escape and returns focus to the CC trigger before exiting fullscreen', async () => {
    const requestFullscreen = vi.fn().mockResolvedValue(undefined);
    const exitFullscreen = vi.fn().mockResolvedValue(undefined);
    const descriptor = Object.getOwnPropertyDescriptor(document, 'fullscreenElement');
    HTMLElement.prototype.requestFullscreen = requestFullscreen;
    Object.defineProperty(document, 'exitFullscreen', {
      configurable: true,
      value: exitFullscreen,
    });
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => region(),
    });

    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    const row = within(surface).getAllByRole('tab')[1];
    row.focus();

    fireEvent.keyDown(document.activeElement ?? surface, { key: 'Escape' });

    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));
    expect(screen.queryByRole('tablist')).toBeNull();
    expect(ccTrigger()).toHaveFocus();
    expect(exitFullscreen).not.toHaveBeenCalled();

    if (descriptor) {
      Object.defineProperty(document, 'fullscreenElement', descriptor);
    }
  });

  it('exits fullscreen on Escape only when no surface is open', async () => {
    const requestFullscreen = vi.fn().mockResolvedValue(undefined);
    const exitFullscreen = vi.fn().mockResolvedValue(undefined);
    const descriptor = Object.getOwnPropertyDescriptor(document, 'fullscreenElement');
    HTMLElement.prototype.requestFullscreen = requestFullscreen;
    Object.defineProperty(document, 'exitFullscreen', {
      configurable: true,
      value: exitFullscreen,
    });
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => region(),
    });

    renderPlayer();
    fireEvent.keyDown(region(), { key: 'Escape' });

    await waitFor(() => expect(exitFullscreen).toHaveBeenCalledTimes(1));

    if (descriptor) {
      Object.defineProperty(document, 'fullscreenElement', descriptor);
    }
  });

  it('closes a stale CC panel when fullscreen exits and restores trigger focus', async () => {
    const descriptor = Object.getOwnPropertyDescriptor(document, 'fullscreenElement');
    let current: Element | null = null;
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => current,
    });

    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    within(surface).getAllByRole('tab')[1].focus();

    current = region();
    document.dispatchEvent(new Event('fullscreenchange'));
    current = null;
    document.dispatchEvent(new Event('fullscreenchange'));

    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));
    expect(screen.queryByRole('tablist')).toBeNull();
    expect(ccTrigger()).toHaveFocus();

    if (descriptor) {
      Object.defineProperty(document, 'fullscreenElement', descriptor);
    }
  });

  it('closes a stale gear menu when fullscreen exits and restores trigger focus', async () => {
    const descriptor = Object.getOwnPropertyDescriptor(document, 'fullscreenElement');
    let current: Element | null = null;
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => current,
    });

    renderPlayer();
    await openGear();
    speedOptions()[0].focus();

    current = region();
    document.dispatchEvent(new Event('fullscreenchange'));
    current = null;
    document.dispatchEvent(new Event('fullscreenchange'));

    await waitFor(() => expect(speedMenu().hasAttribute('hidden')).toBe(true));
    expect(gearTrigger()).toHaveFocus();

    if (descriptor) {
      Object.defineProperty(document, 'fullscreenElement', descriptor);
    }
  });

  it('dismisses the panel on an outside pointerdown and keeps destination focus', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    await openPanel();

    const destination = document.createElement('a');
    destination.href = '#elsewhere';
    destination.textContent = 'elsewhere';
    document.body.append(destination);
    destination.focus();

    fireEvent.pointerDown(destination);

    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));
    expect(destination).toHaveFocus();
    destination.remove();
  });

  it('never dismisses the panel from inside the surface or pointercancel alone', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    fireEvent.pointerDown(surface);
    fireEvent.pointerCancel(video());

    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByRole('tablist')).toBeInTheDocument();
  });

  it('switches surfaces once when the other trigger is pressed', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    await openPanel();

    fireEvent.pointerDown(gearTrigger());
    fireEvent.click(gearTrigger());

    await waitFor(() => expect(speedMenu().hasAttribute('hidden')).toBe(false));
    expect(gearTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(screen.queryByRole('tablist')).toBeNull();
  });

  it('closes the gear menu on Escape and restores trigger focus', async () => {
    renderPlayer();
    await openGear();
    const item = speedOptions()[2];
    item.focus();

    fireEvent.keyDown(item, { key: 'Escape' });

    await waitFor(() => expect(speedMenu().hasAttribute('hidden')).toBe(true));
    expect(gearTrigger()).toHaveAttribute('aria-expanded', 'false');
  });
});

describe('BrowserPlayer hotkey isolation on panel and menu controls', () => {
  it('keeps K, M and F working while a panel control holds focus', async () => {
    const requestFullscreen = vi.fn().mockResolvedValue(undefined);
    HTMLElement.prototype.requestFullscreen = requestFullscreen;

    renderPlayer();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    media.calls.length = 0;
    const tab = within(surface).getByRole('tab', { name: SUBTITLES_LABEL });
    tab.focus();
    fireEvent.keyDown(tab, { key: 'k' });
    await waitFor(() => expect(media.calls).toEqual(['pause']));

    const close = within(surface).getByRole('button', { name: CLOSE_SUBTITLES_PANEL_LABEL });
    close.focus();
    fireEvent.keyDown(close, { key: 'm' });
    expect(video().muted).toBe(true);

    fireEvent.keyDown(close, { key: 'f' });
    expect(requestFullscreen).toHaveBeenCalledTimes(1);
  });

  it('never seeks when a tab or a track row consumes the arrow keys', async () => {
    renderPlayer();
    media.setSeekable(video(), [[0, 100]]);
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    const rows = await within(surface).findAllByRole('radio');
    rows[0].focus();
    fireEvent.keyDown(rows[0], { key: 'ArrowRight' });
    expect(video().currentTime).toBe(0);
    fireEvent.keyDown(rows[0], { key: 'ArrowLeft' });
    expect(video().currentTime).toBe(0);

    const subtitlesTab = within(surface).getByRole('tab', { name: SUBTITLES_LABEL });
    subtitlesTab.focus();
    fireEvent.keyDown(subtitlesTab, { key: 'ArrowRight' });
    expect(video().currentTime).toBe(0);
    expect(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL })).toHaveAttribute(
      'aria-selected',
      'true',
    );
  });

  it('applies exactly one action when panel controls consume Space or Enter', async () => {
    renderPlayer();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    media.calls.length = 0;
    const rows = await within(surface).findAllByRole('radio');
    rows[0].focus();
    fireEvent.keyDown(rows[0], { key: ' ' });
    fireEvent.keyUp(rows[0], { key: ' ' });

    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(media.calls).toEqual([]);
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
  });

  it('leaves the activation of a focused tab to the control without toggling playback', async () => {
    renderPlayer();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    media.calls.length = 0;
    const optionsTab = within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL });
    optionsTab.focus();
    fireEvent.keyDown(optionsTab, { key: ' ' });
    fireEvent.keyUp(optionsTab, { key: ' ' });
    fireEvent.keyDown(optionsTab, { key: 'Enter' });

    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(media.calls).toEqual([]);
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
  });

  it('preserves the ten-second arrow seek from the close control', async () => {
    renderPlayer();
    media.setSeekable(video(), [[0, 100]]);
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    const close = within(surface).getByRole('button', { name: CLOSE_SUBTITLES_PANEL_LABEL });
    close.focus();

    fireEvent.keyDown(close, { key: 'ArrowRight' });
    expect(video().currentTime).toBe(10);
    fireEvent.keyDown(close, { key: 'ArrowLeft' });
    expect(video().currentTime).toBe(0);
  });

  it('preserves the ten-second arrow seek from the speed menu trigger', async () => {
    renderPlayer();
    media.setSeekable(video(), [[0, 100]]);

    gearTrigger().focus();
    fireEvent.keyDown(gearTrigger(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(10);
  });

  it('keeps hotkeys working on a speed menu item without double activation', async () => {
    renderPlayer();
    await act(async () => {
      video().dispatchEvent(new Event('playing'));
    });
    await openGear();

    const item = speedOptions()[1];
    item.focus();
    media.calls.length = 0;

    item.dispatchEvent(new KeyboardEvent('keydown', { key: 'k', bubbles: true, composed: true }));

    await waitFor(() => expect(media.calls).toEqual(['pause']));
    expect(video().playbackRate).toBe(1);
  });

  it('changes speed through keyboard alone while the menu consumes the keys', async () => {
    renderPlayer();
    await openGear();

    const first = speedOptions()[0];
    first.focus();
    first.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, composed: true }),
    );

    const focused = document.activeElement as HTMLElement | null;
    expect(focused).toBe(speedOptions()[1]);
    focused?.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, composed: true }),
    );

    await waitFor(() => expect(video().playbackRate).toBe(0.75));
    await openGear();
    expect(checkedSpeed()).toBe('0.75x');
    expect(media.calls.filter((call) => call === 'pause')).toHaveLength(0);
  });
});

describe('BrowserPlayer surface lifecycle', () => {
  it('resets the surface on movie change and restores focus lost with it', async () => {
    const { rerender } = renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    const rows = await within(surface).findAllByRole('radio');
    rows[0].focus();

    await act(async () => {
      rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    });

    expect(screen.queryByRole('tablist')).toBeNull();
    await waitFor(() => expect(region('Heat')).toHaveFocus());
  });

  it('leaves outside focus untouched on movie change', async () => {
    const outside = document.createElement('button');
    outside.textContent = 'outside';
    document.body.append(outside);

    const { rerender } = renderPlayer();
    fireEvent.click(ccTrigger());
    await openPanel();

    outside.focus();
    await act(async () => {
      rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    });

    expect(outside).toHaveFocus();
    outside.remove();
  });

  it('unmounts without focusing detached nodes or stealing destination focus', async () => {
    const outside = document.createElement('button');
    outside.textContent = 'outside';
    document.body.append(outside);

    const first = renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    within(surface).getAllByRole('tab')[1].focus();

    outside.focus();
    await act(async () => {
      first.unmount();
    });

    expect(outside).toHaveFocus();
    expect(document.activeElement?.isConnected).toBe(true);
    outside.remove();
  });
});

interface CueTrackStub {
  lists: Map<HTMLTrackElement, FakeCueList & { mode: TextTrackMode }>;
  restore: () => void;
}

function installCueTracks(): CueTrackStub {
  const descriptor = Object.getOwnPropertyDescriptor(HTMLTrackElement.prototype, 'track');
  const lists = new Map<HTMLTrackElement, FakeCueList & { mode: TextTrackMode }>();
  Object.defineProperty(HTMLTrackElement.prototype, 'track', {
    configurable: true,
    get(this: HTMLTrackElement) {
      let list = lists.get(this);
      if (!list) {
        list = Object.assign(createFakeCueList(fakeCues()), { mode: 'disabled' as TextTrackMode });
        lists.set(this, list);
      }
      return list;
    },
  });
  return {
    lists,
    restore: () => {
      if (descriptor) Object.defineProperty(HTMLTrackElement.prototype, 'track', descriptor);
    },
  };
}

function liveOverlay(): HTMLElement | null {
  return region().querySelector<HTMLElement>(
    '[data-testid="caption-overlay"]:not([data-surface="preview"])',
  );
}

function liveCaptionTexts(): string[] {
  const overlay = liveOverlay();
  if (!overlay) return [];
  return Array.from(overlay.querySelectorAll<HTMLElement>('[data-testid="caption-box"]')).map(
    (node) => node.textContent ?? '',
  );
}

async function playMedia(title = 'Dune'): Promise<void> {
  await act(async () => {
    await video(region(title)).play();
  });
}

function delayKey(movieId = 1, trackId = 'f8a2c1'): string {
  return `${SUBTITLE_DELAY_KEY_PREFIX}${JSON.stringify([movieId, trackId])}`;
}

async function openOptions(): Promise<HTMLElement> {
  if (ccTrigger().getAttribute('aria-expanded') !== 'true') fireEvent.click(ccTrigger());
  const surface = await openPanel();
  fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL }));
  return surface;
}

function delayValue(surface: HTMLElement): string {
  return surface.querySelector<HTMLElement>('[data-delay-value]')?.textContent ?? '';
}

async function selectTrack(label = 'English', title = 'Dune'): Promise<void> {
  const surface = await openPanelIn(title);
  fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_LABEL }));
  const group = await within(surface).findByRole('radiogroup');
  fireEvent.click(within(group).getByRole('radio', { name: label }));
  await waitFor(() =>
    expect(group.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe(label),
  );
}

async function openPanelIn(title: string): Promise<HTMLElement> {
  if (ccTrigger(title).getAttribute('aria-expanded') !== 'true') fireEvent.click(ccTrigger(title));
  return openPanel(title);
}

describe('BrowserPlayer Options integration', () => {
  let cues: CueTrackStub;
  let listRequests: number;

  beforeEach(() => {
    cues = installCueTracks();
    listRequests = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles', () => {
        listRequests += 1;
        return HttpResponse.json(
          [
            { id: 'f8a2c1', label: 'English', language: 'en', isDefault: true },
            { id: '9d3e70', label: 'Portuguese', language: 'pt', isDefault: false },
          ],
          { status: 200 },
        );
      }),
    );
  });

  afterEach(() => {
    cues.restore();
  });

  it('renders the Options controls inside the delivered panel body without a second panel', async () => {
    renderPlayer();
    const surface = await openOptions();

    expect(within(surface).queryByText(SUBTITLES_OPTIONS_EMPTY_COPY)).toBeNull();
    expect(within(surface).getByText(SUBTITLE_DELAY_LABEL)).toBeInTheDocument();
    expect(within(surface).getByText(SUBTITLE_PREVIEW_SAMPLE_COPY)).toBeInTheDocument();
    expect(within(surface).getAllByRole('tabpanel')).toHaveLength(1);
    expect(surface.querySelectorAll('[role="tabpanel"]')).toHaveLength(2);
    expect(screen.getAllByRole('region', { name: subtitlePanelLabel('Dune') })).toHaveLength(1);
    expect(surface.querySelectorAll('[data-delay-value]')).toHaveLength(1);
  });

  it('keeps the timing cluster disabled until a usable track is selected and editable while Off', async () => {
    renderPlayer();
    const surface = await openOptions();

    expect(within(surface).getByRole('button', { name: RESET_TIMING_LABEL })).toBeDisabled();
    expect(within(surface).getByLabelText(SUBTITLE_BACKGROUND_OPACITY_LABEL)).toBeEnabled();

    await selectTrack('English');
    const reopened = await openOptions();

    await waitFor(() =>
      expect(within(reopened).getByRole('button', { name: RESET_TIMING_LABEL })).toBeEnabled(),
    );

    fireEvent.click(within(reopened).getByRole('tab', { name: SUBTITLES_LABEL }));
    const off = await within(reopened).findByRole('radio', { name: SUBTITLES_OFF_COPY });
    fireEvent.click(off);

    const back = await openOptions();
    await waitFor(() =>
      expect(within(back).getByRole('button', { name: RESET_TIMING_LABEL })).toBeDisabled(),
    );
    expect(within(back).getByLabelText(SUBTITLE_EDGE_LABEL)).toBeEnabled();
  });

  it('persists a stepper change for the selected pair without reloading subtitles or media', async () => {
    renderPlayer();
    await selectTrack('English');
    const surface = await openOptions();
    const requestsBefore = listRequests;
    media.calls.length = 0;

    fireEvent.click(within(surface).getByRole('button', { name: SUBTITLE_DELAY_LATER_LABEL }));

    expect(delayValue(surface)).toBe('+0.1 s');
    expect(window.localStorage.getItem(delayKey())).toBe('100');
    expect(listRequests).toBe(requestsBefore);
    expect(media.calls).toEqual([]);

    fireEvent.click(within(surface).getByRole('button', { name: SUBTITLE_DELAY_LATER_LABEL }), {
      shiftKey: true,
    });
    expect(delayValue(surface)).toBe('+0.6 s');
    expect(window.localStorage.getItem(delayKey())).toBe('600');
  });

  it('shifts the live captions immediately and moves them back on Reset timing', async () => {
    const mediaElement = renderPlayer();
    await selectTrack('English');
    const surface = await openOptions();

    await act(async () => {
      video().currentTime = 1.05;
      video().dispatchEvent(new Event('timeupdate'));
    });
    expect(liveCaptionTexts()).toEqual(['First line']);

    fireEvent.click(within(surface).getByRole('button', { name: SUBTITLE_DELAY_LATER_LABEL }));

    await act(async () => {
      video().dispatchEvent(new Event('timeupdate'));
    });
    expect(liveCaptionTexts()).toEqual([]);

    await act(async () => {
      video().currentTime = 1.15;
      video().dispatchEvent(new Event('timeupdate'));
    });
    expect(liveCaptionTexts()).toEqual(['First line']);

    fireEvent.click(within(surface).getByRole('button', { name: RESET_TIMING_LABEL }));
    expect(delayValue(surface)).toBe('0.0 s');
    expect(window.localStorage.getItem(delayKey())).toBeNull();

    mediaElement.unmount();
  });

  it('reloads a reselected track through a fresh track element', async () => {
    renderPlayer();
    await selectTrack('English');
    const firstElement = video().querySelector('track[data-track-id="f8a2c1"]');
    expect(firstElement).not.toBeNull();

    await selectTrack('Portuguese');
    await selectTrack('English');

    const reselected = video().querySelector('track[data-track-id="f8a2c1"]');
    expect(reselected).not.toBeNull();
    expect(reselected).not.toBe(firstElement);

    await act(async () => {
      video().currentTime = 1.5;
      video().dispatchEvent(new Event('timeupdate'));
    });
    expect(liveCaptionTexts()).toEqual(['First line']);
  });

  it('applies a style change to the preview and the live overlay without refetching', async () => {
    renderPlayer();
    await selectTrack('English');
    const surface = await openOptions();
    await act(async () => {
      video().currentTime = 1.5;
      video().dispatchEvent(new Event('timeupdate'));
    });
    const requestsBefore = listRequests;

    fireEvent.change(within(surface).getByLabelText(SUBTITLE_EDGE_LABEL), {
      target: { value: 'outline' },
    });

    const previewBox = surface.querySelector<HTMLElement>(
      '[data-surface="preview"] [data-testid="caption-box"]',
    );
    expect(previewBox?.style.textShadow).toContain('rgba(0, 0, 0, 0.9)');
    const liveBox = region().querySelector<HTMLElement>(
      '[data-surface="windowed"] [data-testid="caption-box"]',
    );
    expect(liveBox?.style.textShadow).toBe(previewBox?.style.textShadow);
    expect(listRequests).toBe(requestsBefore);
    expect(JSON.parse(window.localStorage.getItem(SUBTITLE_STYLE_KEY) ?? '{}').edge).toBe(
      'outline',
    );
  });

  it('mounts the single live overlay inside the media-chrome fullscreen subtree', async () => {
    renderPlayer();
    await selectTrack('English');
    await act(async () => {
      video().currentTime = 1.5;
      video().dispatchEvent(new Event('timeupdate'));
    });

    const chrome = region().querySelector('media-controller');
    expect(
      chrome?.querySelectorAll('[data-testid="caption-overlay"]:not([data-surface="preview"])'),
    ).toHaveLength(1);
    expect(liveOverlay()?.getAttribute('aria-hidden')).toBe('true');
    expect(liveOverlay()?.getAttribute('data-surface')).toBe('windowed');
  });

  it('does not duplicate a native caption stream alongside the custom overlay', async () => {
    renderPlayer();
    await selectTrack('English');
    await act(async () => {
      video().currentTime = 1.5;
      video().dispatchEvent(new Event('timeupdate'));
    });

    expect(liveCaptionTexts()).toEqual(['First line']);
    expect(video().querySelectorAll('track[kind="subtitles"]')).toHaveLength(2);
    expect(region().querySelectorAll('video')).toHaveLength(1);
    expect(region().querySelectorAll('[data-testid="caption-overlay"]')).toHaveLength(
      ccTrigger().getAttribute('aria-expanded') === 'true' ? 2 : 1,
    );
    expect(cues.lists.size).toBeGreaterThan(0);
  });
});

describe('BrowserPlayer caption visibility while the controls auto-hide (DEV-593 must keep)', () => {
  let cues: CueTrackStub;

  beforeEach(() => {
    cues = installCueTracks();
    server.use(
      http.get('*/api/movies/:id/subtitles', () =>
        HttpResponse.json([{ id: 'f8a2c1', label: 'English', language: 'en', isDefault: true }], {
          status: 200,
        }),
      ),
    );
  });

  afterEach(() => {
    cues.restore();
  });

  it('keeps the live captions on screen when the control bar auto-hides', async () => {
    renderPlayer();
    await selectTrack('English');

    await act(async () => {
      video().currentTime = 1.5;
      video().dispatchEvent(new Event('timeupdate'));
    });

    const chrome = region().querySelector('media-controller');
    const overlay = liveOverlay();
    expect(liveCaptionTexts()).toEqual(['First line']);
    expect(overlay).not.toBeNull();
    expect(chrome?.contains(overlay as HTMLElement)).toBe(true);
    expect((overlay as HTMLElement).hasAttribute('noautohide')).toBe(true);
    expect(controlBar().hasAttribute('noautohide')).toBe(false);
  });
});

describe('BrowserPlayer subtitle delay hotkeys', () => {
  it('moves the delay later and earlier with H and G while playing', async () => {
    renderPlayer();
    await selectTrack('English');
    await playMedia();

    fireEvent.keyDown(region(), { key: 'h' });
    expect(window.localStorage.getItem(delayKey())).toBe('100');

    fireEvent.keyDown(region(), { key: 'h', shiftKey: true });
    expect(window.localStorage.getItem(delayKey())).toBe('600');

    fireEvent.keyDown(region(), { key: 'g' });
    expect(window.localStorage.getItem(delayKey())).toBe('500');

    fireEvent.keyDown(region(), { key: 'g', shiftKey: true });
    expect(window.localStorage.getItem(delayKey())).toBe('0');
  });

  it('keeps the Options value in step with the hotkeys through one shared instance', async () => {
    renderPlayer();
    await selectTrack('English');
    const surface = await openOptions();
    await playMedia();

    fireEvent.keyDown(region(), { key: 'h' });
    fireEvent.keyDown(region(), { key: 'h', shiftKey: true });

    expect(delayValue(surface)).toBe('+0.6 s');
    expect(surface.querySelectorAll('[data-delay-value]')).toHaveLength(1);
  });

  it('ignores G and H while paused', async () => {
    renderPlayer();
    await selectTrack('English');
    await act(async () => {
      video().pause();
    });

    fireEvent.keyDown(region(), { key: 'h' });
    fireEvent.keyDown(region(), { key: 'g' });

    expect(window.localStorage.getItem(delayKey())).toBeNull();
  });

  it('ignores G and H without a usable selected track', async () => {
    renderPlayer();
    await act(async () => {
      await video().play();
    });

    fireEvent.keyDown(region(), { key: 'h' });
    fireEvent.keyDown(region(), { key: 'g' });

    expect(Object.keys(window.localStorage)).toEqual(['media-chrome-pref-muted']);
  });

  it('ignores G and H while the selected track is still loading', async () => {
    let releaseContent!: () => void;
    const contentGate = new Promise<void>((resolve) => {
      releaseContent = resolve;
    });
    server.use(
      http.get('*/api/movies/:id/subtitles/:trackId/content', async () => {
        await contentGate;
        return new HttpResponse('WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nHello.\n', {
          status: 200,
          headers: { 'Content-Type': 'text/vtt; charset=utf-8' },
        });
      }),
    );
    renderPlayer();
    await selectTrack('English');
    await playMedia();

    fireEvent.keyDown(region(), { key: 'h' });
    fireEvent.keyDown(region(), { key: 'g' });

    expect(window.localStorage.getItem(delayKey())).toBeNull();

    await act(async () => {
      releaseContent();
    });
    const surface = await openOptions();
    await waitFor(() =>
      expect(within(surface).getByRole('button', { name: RESET_TIMING_LABEL })).toBeEnabled(),
    );

    fireEvent.keyDown(region(), { key: 'h' });

    expect(window.localStorage.getItem(delayKey())).toBe('100');
  });

  it('ignores G and H when the selected track content is unavailable', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/:trackId/content', () => {
        return new HttpResponse(null, { status: 422 });
      }),
    );
    renderPlayer();
    await selectTrack('English');
    await playMedia();

    fireEvent.keyDown(region(), { key: 'h' });
    fireEvent.keyDown(region(), { key: 'g' });

    expect(window.localStorage.getItem(delayKey())).toBeNull();
  });

  it('ignores G and H from editable, select, range, color and dialog contexts', async () => {
    renderPlayer();
    await selectTrack('English');
    const surface = await openOptions();
    await playMedia();

    const targets: HTMLElement[] = [
      within(surface).getByLabelText(SUBTITLE_BACKGROUND_OPACITY_LABEL),
      within(surface).getByLabelText(SUBTITLE_EDGE_LABEL),
    ];
    const colorInput = document.createElement('input');
    colorInput.type = 'color';
    const textarea = document.createElement('textarea');
    const editable = document.createElement('div');
    editable.setAttribute('contenteditable', 'true');
    const dialog = document.createElement('div');
    dialog.setAttribute('role', 'dialog');
    const nested = document.createElement('button');
    nested.textContent = 'nested';
    dialog.append(nested);
    document.body.append(colorInput, textarea, editable, dialog);
    targets.push(colorInput, textarea, editable, nested);

    for (const target of targets) {
      fireEvent.keyDown(target, { key: 'h', bubbles: true });
      fireEvent.keyDown(target, { key: 'g', bubbles: true });
    }

    expect(window.localStorage.getItem(delayKey())).toBeNull();

    colorInput.remove();
    textarea.remove();
    editable.remove();
    dialog.remove();
  });

  it('ignores G and H with Ctrl, Alt or Meta modifiers', async () => {
    renderPlayer();
    await selectTrack('English');
    await playMedia();

    fireEvent.keyDown(region(), { key: 'h', ctrlKey: true });
    fireEvent.keyDown(region(), { key: 'h', altKey: true });
    fireEvent.keyDown(region(), { key: 'h', metaKey: true });
    fireEvent.keyDown(region(), { key: 'g', ctrlKey: true });
    fireEvent.keyDown(region(), { key: 'g', altKey: true });
    fireEvent.keyDown(region(), { key: 'g', metaKey: true });

    expect(window.localStorage.getItem(delayKey())).toBeNull();
  });

  it('keeps the delay per pair when the movie and track switch rapidly', async () => {
    const { rerender } = renderPlayer();
    await selectTrack('English');
    await playMedia();

    fireEvent.keyDown(region(), { key: 'h' });
    expect(window.localStorage.getItem(delayKey(1, 'f8a2c1'))).toBe('100');

    await act(async () => {
      rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    });
    fireEvent.click(ccTrigger('Heat'));
    const heat = await openPanel('Heat');
    const heatGroup = await within(heat).findByRole('radiogroup');
    fireEvent.click(within(heatGroup).getByRole('radio', { name: 'English' }));
    await waitFor(() =>
      expect(heatGroup.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe(
        'English',
      ),
    );
    await playMedia('Heat');
    fireEvent.click(within(heat).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL }));
    await waitFor(() =>
      expect(within(heat).getByRole('button', { name: RESET_TIMING_LABEL })).toBeEnabled(),
    );

    fireEvent.keyDown(region('Heat'), { key: 'h' });

    expect(window.localStorage.getItem(delayKey(2, 'f8a2c1'))).toBe('100');
    expect(window.localStorage.getItem(delayKey(1, 'f8a2c1'))).toBe('100');
    expect(
      Object.keys(window.localStorage).filter((key) => key.startsWith('lamuflix:')),
    ).toHaveLength(2);
  });

  it('restores a stored pair delay and keeps a never-saved pair at zero', async () => {
    window.localStorage.setItem(delayKey(1, 'f8a2c1'), '-700');
    renderPlayer();
    await selectTrack('English');
    const surface = await openOptions();
    expect(delayValue(surface)).toBe('-0.7 s');

    fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_LABEL }));
    const group = await within(surface).findByRole('radiogroup');
    fireEvent.click(within(group).getByRole('radio', { name: 'Portuguese' }));
    await waitFor(() =>
      expect(group.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe(
        'Portuguese',
      ),
    );

    const back = await openOptions();
    await waitFor(() => expect(delayValue(back)).toBe('0.0 s'));
  });

  it('keeps one shared preference instance under a StrictMode remount', async () => {
    render(
      <StrictMode>
        <BrowserPlayer title="Dune" movieId={1} streamUrl={STREAM} />
      </StrictMode>,
    );
    await selectTrack('English');
    const surface = await openOptions();
    await playMedia();

    fireEvent.keyDown(region(), { key: 'h' });

    expect(window.localStorage.getItem(delayKey())).toBe('100');
    expect(delayValue(surface)).toBe('+0.1 s');
    expect(surface.querySelectorAll('[data-delay-value]')).toHaveLength(1);
  });
});

describe('BrowserPlayer Options and selector coexistence', () => {
  let cues: CueTrackStub;

  beforeEach(() => {
    cues = installCueTracks();
  });

  afterEach(() => {
    cues.restore();
  });

  it('preserves selection, Off and retry behaviour while Options content lives in the same body', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    const group = await within(surface).findByRole('radiogroup');
    const optionsTab = within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL });
    const subtitlesTab = within(surface).getByRole('tab', { name: SUBTITLES_LABEL });

    fireEvent.click(within(group).getByRole('radio', { name: 'English' }));
    await waitFor(() => expect(cues.lists.size).toBeGreaterThan(0));

    fireEvent.click(optionsTab);
    expect(within(surface).getByRole('tabpanel')).not.toHaveAttribute('hidden');
    expect(within(surface).getByText(SUBTITLE_DELAY_LABEL)).toBeInTheDocument();

    fireEvent.click(subtitlesTab);
    const reopened = await within(surface).findByRole('radiogroup');
    expect(reopened.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe(
      'English',
    );

    fireEvent.click(within(reopened).getByRole('radio', { name: SUBTITLES_OFF_COPY }));
    await waitFor(() =>
      expect(reopened.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe(
        SUBTITLES_OFF_COPY,
      ),
    );

    fireEvent.click(ccTrigger());
    await waitFor(() => expect(ccTrigger()).toHaveAttribute('aria-expanded', 'false'));
    fireEvent.click(ccTrigger());
    const reopenedPanel = await openPanel();
    expect(within(reopenedPanel).getByRole('tab', { name: SUBTITLES_LABEL })).toHaveAttribute(
      'aria-selected',
      'true',
    );
  });

  it('keeps the Options tab usable when the track list fails, with retry still offered', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => new HttpResponse(null, { status: 500 })),
    );
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    expect(await within(surface).findByText(SUBTITLES_UNAVAILABLE_COPY)).toBeInTheDocument();

    fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL }));
    const back = await openOptions();
    expect(within(back).getByRole('button', { name: RESET_TIMING_LABEL })).toBeDisabled();

    fireEvent.click(within(back).getByRole('tab', { name: SUBTITLES_LABEL }));
    expect(await within(back).findByText(SUBTITLES_UNAVAILABLE_COPY)).toBeInTheDocument();
  });
});

interface FakeParam {
  value: number;
}

interface FakeAudioNode {
  connections: FakeAudioNode[];
  connect: (target: FakeAudioNode) => FakeAudioNode;
  disconnect: () => void;
}

interface FakeGainNode extends FakeAudioNode {
  gain: FakeParam;
}

interface FakeCompressorNode extends FakeAudioNode {
  threshold: FakeParam;
  knee: FakeParam;
  ratio: FakeParam;
  attack: FakeParam;
  release: FakeParam;
  reduction: number;
}

interface FakeSourceNode extends FakeAudioNode {
  element: HTMLMediaElement;
}

interface FakeAudioContext {
  state: string;
  closed: boolean;
  closeCalls: number;
  resumeCalls: number;
  destination: FakeAudioNode;
  gains: FakeGainNode[];
  compressors: FakeCompressorNode[];
  resume: () => Promise<void>;
  close: () => Promise<void>;
}

interface DeferredResume {
  promise: Promise<void>;
  resolve: () => void;
  reject: (error: unknown) => void;
}

interface BoostAudioHarness {
  contexts: FakeAudioContext[];
  sources: FakeSourceNode[];
  deferResume: () => DeferredResume;
  failResume: (error?: Error) => void;
  failSource: (error?: Error) => void;
  restore: () => void;
}

function installAudioStubs(): BoostAudioHarness {
  const contexts: FakeAudioContext[] = [];
  const sources: FakeSourceNode[] = [];
  const resumePlans: Array<{ promise?: Promise<void>; error?: Error }> = [];
  let sourceError: Error | null = null;

  class FakeNode implements FakeAudioNode {
    connections: FakeAudioNode[] = [];

    connect(target: FakeAudioNode): FakeAudioNode {
      this.connections.push(target);
      return target;
    }

    disconnect(): void {
      this.connections.length = 0;
    }
  }

  class FakeGain extends FakeNode implements FakeGainNode {
    gain: FakeParam = { value: 1 };
  }

  class FakeCompressor extends FakeNode implements FakeCompressorNode {
    threshold: FakeParam = { value: 0 };
    knee: FakeParam = { value: 0 };
    ratio: FakeParam = { value: 1 };
    attack: FakeParam = { value: 0.003 };
    release: FakeParam = { value: 0.25 };
    reduction = 0;
  }

  class FakeSource extends FakeNode implements FakeSourceNode {
    constructor(readonly element: HTMLMediaElement) {
      super();
    }
  }

  class AudioContextDouble {
    state = 'suspended';
    closed = false;
    closeCalls = 0;
    resumeCalls = 0;
    destination = new FakeNode();
    gains: FakeGainNode[] = [];
    compressors: FakeCompressorNode[] = [];

    constructor() {
      contexts.push(this as unknown as FakeAudioContext);
    }

    createGain(): FakeGainNode {
      const node = new FakeGain();
      this.gains.push(node);
      return node;
    }

    createDynamicsCompressor(): FakeCompressorNode {
      const node = new FakeCompressor();
      this.compressors.push(node);
      return node;
    }

    createMediaElementSource(element: HTMLMediaElement): FakeSourceNode {
      if (sourceError) {
        const error = sourceError;
        sourceError = null;
        throw error;
      }
      const node = new FakeSource(element);
      sources.push(node);
      return node;
    }

    resume(): Promise<void> {
      this.resumeCalls += 1;
      const plan = resumePlans.shift();
      if (plan?.promise) {
        return plan.promise.then(() => {
          this.state = 'running';
        });
      }
      if (plan?.error) {
        this.state = 'suspended';
        return Promise.reject(plan.error);
      }
      this.state = 'running';
      return Promise.resolve();
    }

    close(): Promise<void> {
      this.closed = true;
      this.closeCalls += 1;
      this.state = 'closed';
      return Promise.resolve();
    }
  }

  vi.stubGlobal('AudioContext', AudioContextDouble);

  return {
    contexts,
    sources,
    deferResume() {
      let resolveFn: () => void = () => {};
      let rejectFn: (error: unknown) => void = () => {};
      const promise = new Promise<void>((resolve, reject) => {
        resolveFn = resolve;
        rejectFn = reject;
      });
      resumePlans.push({ promise });
      return { promise, resolve: resolveFn, reject: rejectFn };
    },
    failResume(error = new Error('resume was denied')) {
      resumePlans.push({ error });
    },
    failSource(error = new Error('source ownership is uncertain')) {
      sourceError = error;
    },
    restore() {
      vi.unstubAllGlobals();
    },
  };
}

async function chooseBoost(percent: number, title = 'Dune'): Promise<void> {
  const menu = await openSettingsSection(new RegExp(VOLUME_BOOST_LABEL), title);
  const entry = settingsEntries(menu).find(
    (option) => option.dataset.boostOption === String(percent),
  );
  if (!entry) throw new Error(`expected a ${percent} volume boost entry in the settings menu`);
  fireEvent.click(entry);
}

interface PlaybackContinuity {
  time: number;
  paused: boolean;
  volume: number;
  muted: boolean;
  rate: number;
}

function setPlaybackContinuity(element: HTMLVideoElement, expected: PlaybackContinuity): void {
  media.setSeekable(element, [[0, 120]]);
  element.currentTime = expected.time;
  element.volume = expected.volume;
  element.muted = expected.muted;
  element.playbackRate = expected.rate;
}

async function waitForFreshElement(stale: HTMLVideoElement): Promise<void> {
  await waitFor(() => expect(video()).not.toBe(stale));
  // The swapped-in element's listeners attach in passive effects; flush them before events are dispatched.
  await act(async () => {});
}

function expectPlaybackContinuity(element: HTMLVideoElement, expected: PlaybackContinuity): void {
  expect(element.currentTime).toBe(expected.time);
  expect(element.paused).toBe(expected.paused);
  expect(element.volume).toBe(expected.volume);
  expect(element.muted).toBe(expected.muted);
  expect(element.playbackRate).toBe(expected.rate);
}

function BoostHookHarness({
  element,
  onReady,
}: {
  element: HTMLVideoElement;
  onReady: (controls: ReturnType<typeof useBrowserPlayer>) => void;
}) {
  const controls = useBrowserPlayer({ streamUrl: STREAM, movieId: 1 });
  const latest = useRef(controls);
  const ready = useRef(onReady);

  useLayoutEffect(() => {
    latest.current = controls;
    ready.current = onReady;
  }, [controls, onReady]);

  useLayoutEffect(() => {
    const active = latest.current;
    active.videoRef.current = element;
    ready.current(active);
  }, [element]);

  return null;
}

describe('BrowserPlayer Phase 2 volume boost', () => {
  it('maps 200 and 300 percent to gain 2 and 3 and resets to unity at Off', async () => {
    audio = installAudioStubs();
    renderPlayer();

    expect(audio.sources).toHaveLength(0);

    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    expect(audio.contexts).toHaveLength(1);
    expect(audio.contexts[0].gains[0].gain.value).toBe(2);

    await chooseBoost(300);
    await waitFor(() => expect(audio.contexts[0].gains[0].gain.value).toBe(3));

    await chooseBoost(100);
    await waitFor(() => expect(audio.contexts[0].gains[0].gain.value).toBe(1));
    expect(audio.sources).toHaveLength(1);
    expect(audio.contexts[0].gains[0].connections).toEqual([audio.contexts[0].destination]);
    expect(audio.contexts[0].compressors).toHaveLength(0);
  });

  it('keeps gain purely multiplicative through 300 percent with no compressor or limiter', async () => {
    audio = installAudioStubs();
    renderPlayer();

    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));

    expect(audio.contexts[0].gains[0].gain.value).toBe(2);
    expect(audio.contexts[0].compressors).toHaveLength(0);

    await chooseBoost(300);
    await waitFor(() => expect(audio.contexts[0].gains[0].gain.value).toBe(3));
    expect(audio.contexts[0].compressors).toHaveLength(0);
  });

  it('keeps native playback with no boost item when Web Audio is missing', async () => {
    renderPlayer();
    await settlePlayback();

    const menu = await openSettings();
    expect(menu.textContent).not.toContain(VOLUME_BOOST_LABEL);
    expect(screen.queryByRole('slider', { name: VOLUME_BOOST_LABEL })).toBeNull();
    expect(media.calls).toContain(`src:${STREAM}`);
    expect(media.calls).toContain('play');
  });

  it('hides boost from the menu and leaves native playback for an ineligible source', async () => {
    audio = installAudioStubs();
    renderPlayer({ streamUrl: UNVERIFIED_MATCHING_STREAM });
    await settlePlayback(UNVERIFIED_MATCHING_STREAM);

    const menu = await openSettings();
    expect(menu.textContent).not.toContain(VOLUME_BOOST_LABEL);
    expect(screen.queryByRole('slider', { name: VOLUME_BOOST_LABEL })).toBeNull();
    expect(media.calls).toContain(`src:${UNVERIFIED_MATCHING_STREAM}`);
    expect(media.calls).toContain('play');
    expect(audio.contexts).toHaveLength(0);
    expect(audio.sources).toHaveLength(0);
  });

  it.each([
    ['a cross-origin URL with the library path', 'https://other.example/api/movies/1/stream'],
    ['an indirect blob source', 'blob:http://localhost:3000/9f2d'],
    ['a matching URL with an unverified delivery query', UNVERIFIED_MATCHING_STREAM],
    ['a segmented path outside the verified class', '/api/movies/1/stream/segments/1.m4s'],
  ])('hides boost and leaves native playback for %s', async (_label, streamUrl) => {
    audio = installAudioStubs();
    renderPlayer({ streamUrl });
    await settlePlayback(streamUrl);

    const menu = await openSettings();
    expect(menu.textContent).not.toContain(VOLUME_BOOST_LABEL);
    expect(screen.queryByRole('slider', { name: VOLUME_BOOST_LABEL })).toBeNull();
    expect(media.calls).toContain(`src:${streamUrl}`);
    expect(media.calls).toContain('play');
    expect(audio.contexts).toHaveLength(0);
    expect(audio.sources).toHaveLength(0);
  });

  it('does not activate on focus or keydown alone and keeps the menu keys owned', async () => {
    audio = installAudioStubs();
    renderPlayer();
    await settlePlayback();

    await openSettings();
    expect(audio.contexts).toHaveLength(0);
    expect(audio.sources).toHaveLength(0);

    media.setSeekable(video(), [[0, 60]]);
    video().currentTime = 5;
    const firstItem = within(settingsMenu()).getAllByRole('menuitem')[0];
    firstItem.focus();
    expect(fireEvent.keyDown(firstItem, { key: 'ArrowRight' })).toBe(true);
    expect(video().currentTime).toBe(5);
    expect(audio.sources).toHaveLength(0);

    await chooseBoost(125);
    await waitFor(() => expect(audio.contexts[0].gains[0].gain.value).toBe(1.25));
    expect(audio.sources).toHaveLength(1);

    fireEvent.keyDown(region(), { key: 'ArrowRight' });
    expect(video().currentTime).toBe(15);
    fireEvent.keyDown(region(), { key: 'm' });
    expect(video().muted).toBe(true);
    fireEvent.keyDown(region(), { key: 'k' });
    expect(media.calls.at(-1)).toBe('pause');
  });

  it('multiplies stock volume and mute without replacing them', async () => {
    audio = installAudioStubs();
    renderPlayer();

    const element = video();
    element.volume = 0.4;
    element.muted = true;
    await chooseBoost(200);

    await waitFor(() => expect(audio.sources).toHaveLength(1));
    expect(audio.sources[0].element).toBe(element);
    expect(audio.contexts[0].gains[0].gain.value).toBe(2);
    expect(element.volume).toBe(0.4);
    expect(element.muted).toBe(true);

    fireEvent.keyDown(region(), { key: 'm' });
    expect(element.muted).toBe(false);
    expect(audio.contexts[0].gains[0].gain.value).toBe(2);
  });

  it('keeps no boost control in the bar in windowed and fullscreen playback', async () => {
    audio = installAudioStubs();
    renderPlayer();
    await chooseBoost(150);

    expect(within(controlBar()).queryByRole('slider', { name: VOLUME_BOOST_LABEL })).toBeNull();
    expect(within(controlBar()).queryByText(RESET_BOOST_COPY)).toBeNull();
    expect(controlBar().querySelector('input[data-boost-range]')).toBeNull();
    expect(controlBar().textContent).not.toContain(VOLUME_BOOST_LABEL);

    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => region(),
    });
    fireEvent(document, new Event('fullscreenchange'));

    expect(within(controlBar()).queryByRole('slider', { name: VOLUME_BOOST_LABEL })).toBeNull();
    expect(within(controlBar()).queryByRole('button', { name: RESET_BOOST_COPY })).toBeNull();
    expect(controlBar().textContent).not.toContain(VOLUME_BOOST_LABEL);
  });

  it('binds once across repeated activation and re-render', async () => {
    audio = installAudioStubs();
    const { rerender } = renderPlayer();

    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const context = audio.contexts[0];

    await chooseBoost(250);
    await waitFor(() => expect(context.gains[0].gain.value).toBe(2.5));
    rerender(<BrowserPlayer title="Dune" movieId={1} streamUrl={STREAM} />);

    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
    expect(context.gains).toHaveLength(1);
    expect(context.compressors).toHaveLength(0);
    expect(context.closed).toBe(false);
    expect(context.resumeCalls).toBeGreaterThanOrEqual(1);
  });

  it('binds the replacement element once after an actual remount', async () => {
    audio = installAudioStubs();
    const first = renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const firstVideo = video();

    first.unmount();
    renderPlayer();
    const secondVideo = video();
    expect(secondVideo).not.toBe(firstVideo);

    await chooseBoost(175);
    await waitFor(() => expect(audio.sources).toHaveLength(2));
    expect(audio.sources[1].element).toBe(secondVideo);
    expect(audio.contexts).toHaveLength(2);
    expect(audio.contexts[1].gains[0].gain.value).toBe(1.75);
  });

  it('reuses the live binding when the hook reinitializes on the same actual element', async () => {
    audio = installAudioStubs();
    renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const element = video();
    const context = audio.contexts[0];
    let fresh: ReturnType<typeof useBrowserPlayer> | null = null;

    render(
      <BoostHookHarness
        element={element}
        onReady={(controls) => {
          fresh = controls;
        }}
      />,
    );
    await act(async () => {
      expect(fresh).not.toBeNull();
      await (fresh as ReturnType<typeof useBrowserPlayer>).setBoost(220);
    });

    expect(video()).toBe(element);
    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
    expect(audio.sources[0].element).toBe(element);
    expect(context.closed).toBe(false);
    expect(context.gains[0].gain.value).toBe(2.2);
  });

  it('keeps a still-live unbound element when a resume attempt is rejected', async () => {
    audio = installAudioStubs();
    const pending = audio.deferResume();
    renderPlayer();
    const element = video();

    await chooseBoost(200);
    await act(async () => {
      pending.reject(new Error('resume denied'));
    });

    expect(audio.sources).toHaveLength(0);
    expect(audio.contexts[0].closed).toBe(true);
    expect(video()).toBe(element);
    expect(element.isConnected).toBe(true);
    expect(media.calls).toContain(`src:${STREAM}`);
  });

  it('attaches to neither element when a resume completes after the source changed', async () => {
    audio = installAudioStubs();
    const pending = audio.deferResume();
    const { rerender } = renderPlayer();
    const oldElement = video();

    await chooseBoost(200);
    rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    await act(async () => {
      pending.resolve();
    });

    expect(audio.sources).toHaveLength(0);
    expect(audio.contexts[0].closed).toBe(true);
    const heatVideo = video(region('Heat'));
    expect(heatVideo).toBe(oldElement);
    expect(audio.sources.every((source) => source.element !== heatVideo)).toBe(true);
  });

  it('attaches to nothing when a resume completes after unmount', async () => {
    audio = installAudioStubs();
    const pending = audio.deferResume();
    const view = renderPlayer();
    const oldElement = video();

    await chooseBoost(200);
    view.unmount();
    await act(async () => {
      pending.resolve();
    });

    expect(audio.sources).toHaveLength(0);
    expect(audio.contexts[0].closed).toBe(true);
    expect(oldElement.isConnected).toBe(false);
  });

  it('recovers the element and clears active boost when resuming a suspended bound context rejects', async () => {
    audio = installAudioStubs();
    renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const oldElement = video();
    const context = audio.contexts[0];
    context.state = 'suspended';
    const pending = audio.deferResume();

    await chooseBoost(250);
    await act(async () => {
      pending.reject(new Error('resume denied'));
    });

    await waitFor(() => expect(video()).not.toBe(oldElement));
    expect(context.closed).toBe(true);
    expect(video().isConnected).toBe(true);
  });

  it('recovers the element when resuming a suspended bound context stays suspended', async () => {
    audio = installAudioStubs();
    renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const oldElement = video();
    const context = audio.contexts[0];
    context.state = 'suspended';
    const originalResume = context.resume.bind(context);
    context.resume = () => {
      context.resumeCalls += 1;
      return Promise.resolve();
    };

    await chooseBoost(250);

    await waitFor(() => expect(video()).not.toBe(oldElement));
    expect(context.closed).toBe(true);
    expect(video().isConnected).toBe(true);
    context.resume = originalResume;
  });

  it('does not recover when a suspended bound context resume rejects after unmount', async () => {
    audio = installAudioStubs();
    const view = renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const oldElement = video();
    const context = audio.contexts[0];
    context.state = 'suspended';
    const pending = audio.deferResume();

    await chooseBoost(250);
    view.unmount();
    await act(async () => {
      pending.reject(new Error('resume denied'));
    });

    expect(context.closeCalls).toBe(1);
    expect(oldElement.isConnected).toBe(false);
  });

  it('recovers on a fresh native element with playback continuity after uncertain ownership', async () => {
    audio = installAudioStubs();
    audio.failSource();
    renderPlayer();
    await settlePlayback();
    const oldElement = video();
    const continuity: PlaybackContinuity = {
      time: 42,
      paused: true,
      volume: 0.6,
      muted: true,
      rate: 1.5,
    };
    setPlaybackContinuity(oldElement, continuity);
    act(() => {
      oldElement.pause();
    });
    media.calls.length = 0;

    await chooseBoost(200);
    await waitForFreshElement(oldElement);
    const freshElement = video();

    expect(audio.sources).toHaveLength(0);
    expect(audio.sources.every((source) => source.element !== freshElement)).toBe(true);
    expect(media.calls).not.toContain('play');
    expect(freshElement.currentTime).toBe(0);
    media.setSeekable(freshElement, [[0, 120]]);
    fireEvent(freshElement, new Event('loadedmetadata'));
    expectPlaybackContinuity(freshElement, continuity);
    expect(audio.sources).toHaveLength(0);
  });

  it('recovers on a fresh native element when a bound source becomes ineligible', async () => {
    audio = installAudioStubs();
    const { rerender } = renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const oldElement = video();
    const continuity: PlaybackContinuity = {
      time: 73,
      paused: false,
      volume: 0.75,
      muted: false,
      rate: 1.25,
    };
    setPlaybackContinuity(oldElement, continuity);
    await act(async () => {
      await oldElement.play();
    });

    rerender(<BrowserPlayer title="Dune" movieId={1} streamUrl={UNVERIFIED_MATCHING_STREAM} />);
    await waitForFreshElement(oldElement);
    const freshElement = video();

    expect(screen.queryByRole('slider', { name: VOLUME_BOOST_LABEL })).toBeNull();
    expect(media.calls).toContain(`src:${UNVERIFIED_MATCHING_STREAM}`);
    expect(audio.sources).toHaveLength(1);
    expect(audio.sources.every((source) => source.element !== freshElement)).toBe(true);
    expect(audio.contexts[0].closed).toBe(true);
    expect(freshElement.currentTime).toBe(0);
    await waitFor(() => expect(media.calls).toContain(`src:${UNVERIFIED_MATCHING_STREAM}`));
    await waitFor(() => expect(freshElement.paused).toBe(false));
    expect(video()).toBe(freshElement);
    media.setSeekable(freshElement, [[0, 120]]);
    fireEvent(freshElement, new Event('loadedmetadata'));
    expectPlaybackContinuity(freshElement, continuity);
  });

  it('carries caption selection and delay over to the fresh native element', async () => {
    const cues = installCueTracks();
    server.use(
      http.get('*/api/movies/:id/subtitles', () =>
        HttpResponse.json([{ id: 'f8a2c1', label: 'English', language: 'en', isDefault: true }]),
      ),
    );
    audio = installAudioStubs();
    const { rerender } = renderPlayer();
    await selectTrack('English');
    const options = await openOptions();
    fireEvent.click(within(options).getByRole('button', { name: SUBTITLE_DELAY_LATER_LABEL }));
    expect(delayValue(options)).toBe('+0.1 s');

    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const oldElement = video();

    rerender(<BrowserPlayer title="Dune" movieId={1} streamUrl={UNVERIFIED_MATCHING_STREAM} />);
    await waitForFreshElement(oldElement);

    expect(video().querySelector('track[data-track-id="f8a2c1"]')).not.toBeNull();
    const reopened = await openOptions();
    expect(delayValue(reopened)).toBe('+0.1 s');
    cues.restore();
  });
});

const BOOST_STORAGE_KEY = 'lamuflix:volume-boost:v1';

type HookControls = ReturnType<typeof useBrowserPlayer>;

interface HookCapture {
  controls: HookControls | null;
}

interface HookLifetimePlayerProps {
  element: HTMLVideoElement;
  streamUrl?: string;
  movieId?: number | string;
  publish: (controls: HookControls) => void;
}

function HookLifetimePlayer({
  element,
  streamUrl = STREAM,
  movieId = 1,
  publish,
}: HookLifetimePlayerProps) {
  const controls = useBrowserPlayer({ streamUrl, movieId });
  const videoRef = controls.videoRef;
  const startedRef = useRef(false);
  useLayoutEffect(() => {
    videoRef.current = element;
    if (!startedRef.current) {
      startedRef.current = true;
      controls.retry();
    }
    publish(controls);
  });
  return null;
}

const hookElements: HTMLVideoElement[] = [];

function hookElement(): HTMLVideoElement {
  const element = document.createElement('video');
  document.body.append(element);
  hookElements.push(element);
  return element;
}

function hookControls(capture: HookCapture): HookControls {
  if (!capture.controls) throw new Error('expected the hook harness to publish controls');
  return capture.controls;
}

function renderHookPlayer(
  element: HTMLVideoElement,
  overrides: { streamUrl?: string; movieId?: number | string } = {},
): { capture: HookCapture; view: ReturnType<typeof render> } {
  const capture: HookCapture = { controls: null };
  const publish = (controls: HookControls) => {
    capture.controls = controls;
  };
  const view = render(<HookLifetimePlayer element={element} publish={publish} {...overrides} />);
  return { capture, view };
}

function hookSourceLoads(source = STREAM): number {
  return media.calls.filter((call) => call === `src:${source}`).length;
}

async function waitForHookSourceLoads(count: number, source = STREAM): Promise<void> {
  await waitFor(() => expect(hookSourceLoads(source)).toBeGreaterThanOrEqual(count));
}

afterEach(() => {
  for (const element of hookElements.splice(0)) element.remove();
});

describe('BrowserPlayer volume boost without persistence', () => {
  it('reads and writes no boost value and removes only the legacy key by exact key on load', async () => {
    audio = installAudioStubs();
    window.localStorage.setItem(BOOST_STORAGE_KEY, '150');
    const getItem = vi.spyOn(Storage.prototype, 'getItem');
    const setItem = vi.spyOn(Storage.prototype, 'setItem');
    const removeItem = vi.spyOn(Storage.prototype, 'removeItem');

    const { capture } = renderHookPlayer(hookElement());
    await waitFor(() => expect(removeItem).toHaveBeenCalled());

    expect(getItem.mock.calls.map(([key]) => key)).not.toContain(BOOST_STORAGE_KEY);
    expect(setItem.mock.calls.map(([key]) => key)).not.toContain(BOOST_STORAGE_KEY);
    expect(removeItem.mock.calls.map(([key]) => key)).toStrictEqual([BOOST_STORAGE_KEY]);

    await act(async () => {
      hookControls(capture).setBoost(175);
    });

    expect(getItem.mock.calls.map(([key]) => key)).not.toContain(BOOST_STORAGE_KEY);
    expect(setItem.mock.calls.map(([key]) => key)).not.toContain(BOOST_STORAGE_KEY);
    expect(window.localStorage.getItem(BOOST_STORAGE_KEY)).toBeNull();
  });

  it('keeps unrelated storage, including subtitle preferences, through the load', async () => {
    audio = installAudioStubs();
    const subtitleDelayKey = `${SUBTITLE_DELAY_KEY_PREFIX}1:f8a2c1`;
    window.localStorage.setItem(BOOST_STORAGE_KEY, '175');
    window.localStorage.setItem(SUBTITLE_STYLE_KEY, '{"edge":"outline"}');
    window.localStorage.setItem(subtitleDelayKey, '100');
    window.localStorage.setItem('unrelated-preference', 'kept');

    renderHookPlayer(hookElement());
    await waitFor(() => expect(window.localStorage.getItem(BOOST_STORAGE_KEY)).toBeNull());

    expect(window.localStorage.getItem(SUBTITLE_STYLE_KEY)).toBe('{"edge":"outline"}');
    expect(window.localStorage.getItem(subtitleDelayKey)).toBe('100');
    expect(window.localStorage.getItem('unrelated-preference')).toBe('kept');
  });

  it('starts at Off with unity gain on a page load that saw a saved value', async () => {
    audio = installAudioStubs();
    window.localStorage.setItem(BOOST_STORAGE_KEY, '150');

    const { capture } = renderHookPlayer(hookElement());
    await waitForHookSourceLoads(1);

    expect(hookControls(capture).boostPercent).toBe(BOOST_MIN_PERCENT);
    expect(audio.contexts).toHaveLength(0);
    expect(audio.sources).toHaveLength(0);
  });

  it('resets to Off with unity gain on a movie change that keeps the element', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    const { capture, view } = renderHookPlayer(element);
    await waitForHookSourceLoads(1);
    await act(async () => {
      hookControls(capture).setBoost(175);
    });
    await waitFor(() => expect(audio.contexts[0].gains[0].gain.value).toBe(1.75));
    const context = audio.contexts[0];

    view.rerender(
      <HookLifetimePlayer
        element={element}
        publish={(next) => {
          capture.controls = next;
        }}
        streamUrl="/api/movies/2/stream"
        movieId={2}
      />,
    );
    await waitForHookSourceLoads(1, '/api/movies/2/stream');

    expect(hookControls(capture).boostPercent).toBe(BOOST_MIN_PERCENT);
    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
    expect(context.closed).toBe(false);
    expect(context.gains[0].gain.value).toBe(1);
  });

  it('leaves playback usable when boost storage throws at every step', async () => {
    audio = installAudioStubs();
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('storage read denied');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage write denied');
    });
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('storage delete denied');
    });

    const { capture } = renderHookPlayer(hookElement());
    await waitForHookSourceLoads(1);
    await act(async () => {
      hookControls(capture).setBoost(150);
    });

    await waitFor(() => expect(audio.sources).toHaveLength(1));
    expect(audio.contexts[0].gains[0].gain.value).toBe(1.5);
    expect(hookControls(capture).status).not.toBe('error');
    expect(hookSourceLoads()).toBeGreaterThanOrEqual(1);
  });
});

describe('BrowserPlayer hook boost lifecycle', () => {
  it('acquires no audio resources when Off is chosen', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    const { capture } = renderHookPlayer(element);
    await waitForHookSourceLoads(1);

    await act(async () => {
      hookControls(capture).setBoost(BOOST_MIN_PERCENT);
    });

    expect(audio.contexts).toHaveLength(0);
    expect(audio.sources).toHaveLength(0);
    expect(element.isConnected).toBe(true);
    expect(hookSourceLoads()).toBeGreaterThanOrEqual(1);
  });

  it('resets an active boost to unity when Off is chosen without acquiring more resources', async () => {
    audio = installAudioStubs();
    const { capture } = renderHookPlayer(hookElement());
    await waitForHookSourceLoads(1);
    await act(async () => {
      hookControls(capture).setBoost(150);
    });
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const context = audio.contexts[0];

    await act(async () => {
      hookControls(capture).setBoost(BOOST_MIN_PERCENT);
    });

    expect(context.gains[0].gain.value).toBe(1);
    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
    expect(audio.sources[0].connections).toStrictEqual([context.gains[0]]);
  });

  it('acquires the graph only for an eligible above-Off selection and reuses it', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    const { capture } = renderHookPlayer(element);
    await waitForHookSourceLoads(1);
    expect(audio.contexts).toHaveLength(0);

    await act(async () => {
      hookControls(capture).setBoost(125);
    });
    await waitFor(() => expect(audio.sources).toHaveLength(1));

    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources[0].element).toBe(element);
    expect(audio.contexts[0].gains[0].gain.value).toBe(1.25);

    await act(async () => {
      hookControls(capture).setBoost(200);
    });

    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
    expect(audio.contexts[0].gains[0].gain.value).toBe(2);
  });

  it('refuses an ineligible selection at the hook entry point', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    const ineligible = 'https://other.example/api/movies/1/stream';
    const { capture } = renderHookPlayer(element, { streamUrl: ineligible });
    await waitForHookSourceLoads(1, ineligible);

    await act(async () => {
      hookControls(capture).setBoost(175);
    });

    expect(audio.contexts).toHaveLength(0);
    expect(audio.sources).toHaveLength(0);
    expect(element.isConnected).toBe(true);
    expect(hookControls(capture).status).not.toBe('error');
  });

  it('cancels a pending activation when the media element ownership changes', async () => {
    audio = installAudioStubs();
    const first = hookElement();
    const { capture, view } = renderHookPlayer(first);
    await waitForHookSourceLoads(1);
    const pending = audio.deferResume();

    await act(async () => {
      hookControls(capture).setBoost(200);
    });

    const second = hookElement();
    view.rerender(
      <HookLifetimePlayer
        element={second}
        publish={(next) => {
          capture.controls = next;
        }}
      />,
    );
    await act(async () => {
      pending.resolve();
    });

    expect(audio.sources).toHaveLength(0);
    expect(audio.contexts[0].closed).toBe(true);
  });

  it('cancels a pending activation when the source changes and ignores the late completion', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    const { capture } = renderHookPlayer(element);
    await waitForHookSourceLoads(1);
    const pending = audio.deferResume();

    await act(async () => {
      hookControls(capture).setBoost(175);
    });
    await act(async () => {
      hookControls(capture).retry();
    });
    await waitForHookSourceLoads(2);
    await act(async () => {
      hookControls(capture).setBoost(200);
    });
    await act(async () => {
      pending.resolve();
    });

    expect(audio.contexts[0].closed).toBe(true);
    await waitFor(() => expect(audio.sources).toHaveLength(1));

    expect(hookControls(capture).boostPercent).toBe(200);
    expect(audio.sources[0].element).toBe(element);
    expect(audio.contexts[1].gains[0].gain.value).toBe(2);
  });

  it('ignores a late completion from a superseded selection', async () => {
    audio = installAudioStubs();
    const { capture } = renderHookPlayer(hookElement());
    await waitForHookSourceLoads(1);
    const pending = audio.deferResume();

    await act(async () => {
      hookControls(capture).setBoost(200);
    });
    await act(async () => {
      hookControls(capture).setBoost(BOOST_MIN_PERCENT);
    });
    await act(async () => {
      pending.resolve();
    });

    expect(hookControls(capture).boostPercent).toBe(BOOST_MIN_PERCENT);
    expect(audio.sources).toHaveLength(0);
    expect(audio.contexts[0].closed).toBe(true);
  });

  it('keeps the active gain and graph across an eligible same-movie source change on the same element', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    const { capture } = renderHookPlayer(element);
    await waitForHookSourceLoads(1);
    await act(async () => {
      hookControls(capture).setBoost(200);
    });
    await waitFor(() => expect(audio.contexts[0].gains[0].gain.value).toBe(2));
    const context = audio.contexts[0];

    await act(async () => {
      hookControls(capture).retry();
    });
    await waitForHookSourceLoads(2);

    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
    expect(context.closed).toBe(false);
    expect(context.gains[0].gain.value).toBe(2);
  });

  it('keeps exactly one playable binding across a temporary detach and remount of the retained element', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    const first = renderHookPlayer(element);
    await waitForHookSourceLoads(1);
    await act(async () => {
      hookControls(first.capture).setBoost(200);
    });
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const context = audio.contexts[0];

    first.view.unmount();
    expect(element.isConnected).toBe(true);

    const second = renderHookPlayer(element);
    await act(async () => {});

    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
    expect(audio.sources[0].element).toBe(element);
    expect(audio.sources[0].connections).toStrictEqual([context.gains[0]]);
    expect(context.closed).toBe(false);
    expect(context.gains[0].gain.value).toBe(2);

    await act(async () => {
      hookControls(second.capture).setBoost(250);
    });
    await waitFor(() => expect(context.gains[0].gain.value).toBe(2.5));

    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
  });

  it('disconnects the owned nodes and closes the owned context exactly once on final retirement', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    const { capture, view } = renderHookPlayer(element);
    await waitForHookSourceLoads(1);
    await act(async () => {
      hookControls(capture).setBoost(200);
    });
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const context = audio.contexts[0];
    const source = audio.sources[0];
    const gain = context.gains[0];

    element.remove();
    view.unmount();

    await waitFor(() => expect(context.closed).toBe(true));
    expect(context.closeCalls).toBe(1);
    expect(source.connections).toHaveLength(0);
    expect(gain.connections).toHaveLength(0);
  });

  it('activates on a fresh element for its own selection', async () => {
    audio = installAudioStubs();
    const firstElement = hookElement();
    const first = renderHookPlayer(firstElement);
    await waitForHookSourceLoads(1);
    await act(async () => {
      hookControls(first.capture).setBoost(200);
    });
    await waitFor(() => expect(audio.sources).toHaveLength(1));

    const secondElement = hookElement();
    const second = renderHookPlayer(secondElement);
    await act(async () => {});
    expect(audio.contexts).toHaveLength(1);

    await act(async () => {
      hookControls(second.capture).setBoost(150);
    });
    await waitFor(() => expect(audio.sources).toHaveLength(2));

    expect(audio.sources[1].element).toBe(secondElement);
    expect(audio.contexts[1].gains[0].gain.value).toBe(1.5);
  });

  it('multiplies gain on top of base volume and mute silences at any boost', async () => {
    audio = installAudioStubs();
    const element = hookElement();
    element.volume = 0.35;
    const { capture } = renderHookPlayer(element);
    await waitForHookSourceLoads(1);

    await act(async () => {
      hookControls(capture).setBoost(300);
    });
    await waitFor(() => expect(audio.contexts[0].gains[0].gain.value).toBe(3));

    expect(element.volume).toBe(0.35);
    expect(element.muted).toBe(false);

    await act(async () => {
      hookControls(capture).toggleMute();
    });

    expect(element.muted).toBe(true);
    expect(audio.contexts[0].gains[0].gain.value).toBe(3);
    expect(audio.sources).toHaveLength(1);
  });

  it('leaves native playback usable after a failed activation', async () => {
    audio = installAudioStubs();
    audio.failSource();
    const element = hookElement();
    const { capture } = renderHookPlayer(element);
    await waitForHookSourceLoads(1);

    await act(async () => {
      hookControls(capture).setBoost(200);
    });

    await waitFor(() => expect(audio.contexts[0].closed).toBe(true));

    expect(audio.sources).toHaveLength(0);
    expect(element.isConnected).toBe(true);
    expect(hookSourceLoads()).toBeGreaterThanOrEqual(1);
    expect(hookControls(capture).status).not.toBe('error');
  });
});

describe('BrowserPlayer Phase 4 remediation regressions', () => {
  it('closes the live boost context on unmount with an active boost', async () => {
    audio = installAudioStubs();
    const first = renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));

    first.unmount();

    await waitFor(() => expect(audio.contexts[0].closed).toBe(true));
    expect(audio.contexts[0].state).toBe('closed');
  });

  it('holds the saved seek at zero until metadata, then restores it inside the seekable range', async () => {
    audio = installAudioStubs();
    audio.failSource();
    renderPlayer();
    // Let the initial load finish its play() before recording calls; otherwise a late initial
    // play() lands after the clear and reads as a play on the swapped-in element.
    await settlePlayback();
    const oldElement = video();
    const continuity: PlaybackContinuity = {
      time: 42,
      paused: true,
      volume: 0.6,
      muted: true,
      rate: 1.5,
    };
    setPlaybackContinuity(oldElement, continuity);
    act(() => {
      oldElement.pause();
    });
    media.calls.length = 0;

    await chooseBoost(200);
    await waitForFreshElement(oldElement);
    const freshElement = video();

    expect(freshElement.currentTime).toBe(0);
    media.setSeekable(freshElement, [[0, 120]]);
    fireEvent(freshElement, new Event('loadedmetadata'));
    expectPlaybackContinuity(freshElement, continuity);
    expect(media.calls).not.toContain('play');
  });

  it('leaves the native position alone when the saved seek falls outside the fresh seekable range', async () => {
    audio = installAudioStubs();
    audio.failSource();
    renderPlayer();
    await settlePlayback();
    const oldElement = video();
    setPlaybackContinuity(oldElement, {
      time: 200,
      paused: true,
      volume: 0.6,
      muted: true,
      rate: 1.5,
    });
    act(() => {
      oldElement.pause();
    });
    media.calls.length = 0;

    await chooseBoost(200);
    await waitForFreshElement(oldElement);
    const freshElement = video();

    media.setSeekable(freshElement, [[0, 120]]);
    fireEvent(freshElement, new Event('loadedmetadata'));

    expect(freshElement.currentTime).toBe(0);
    expect(freshElement.volume).toBe(0.6);
    expect(media.calls).not.toContain('play');
  });

  it('restores the saved seek when it falls inside a later replacement seekable range', async () => {
    audio = installAudioStubs();
    audio.failSource();
    renderPlayer();
    await settlePlayback();
    const oldElement = video();
    const continuity: PlaybackContinuity = {
      time: 42,
      paused: true,
      volume: 0.6,
      muted: true,
      rate: 1.5,
    };
    setPlaybackContinuity(oldElement, continuity);
    act(() => {
      oldElement.pause();
    });
    media.calls.length = 0;

    await chooseBoost(200);
    await waitForFreshElement(oldElement);
    const freshElement = video();

    expect(freshElement.currentTime).toBe(0);
    media.setSeekable(freshElement, [
      [0, 10],
      [30, 120],
    ]);
    fireEvent(freshElement, new Event('loadedmetadata'));
    expectPlaybackContinuity(freshElement, continuity);
    expect(media.calls).not.toContain('play');
  });

  it('requests playback on Retry after a non-seekable paused recovery', async () => {
    audio = installAudioStubs();
    audio.failSource();
    renderPlayer();
    await settlePlayback();
    const oldElement = video();
    setPlaybackContinuity(oldElement, {
      time: 42,
      paused: true,
      volume: 0.6,
      muted: true,
      rate: 1.5,
    });
    act(() => {
      oldElement.pause();
    });
    media.calls.length = 0;

    await chooseBoost(200);
    await waitForFreshElement(oldElement);
    const freshElement = video();
    media.setSeekable(freshElement, []);
    fireEvent(freshElement, new Event('loadedmetadata'));
    expect(freshElement.currentTime).toBe(0);
    expect(media.calls).not.toContain('play');

    act(() => {
      freshElement.dispatchEvent(new Event('error'));
    });
    media.calls.length = 0;
    fireEvent.click(await screen.findByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(media.calls).toContain('play'));
    expect(video()).toBe(freshElement);
  });

  it('retains the live binding across an eligible source change after a reload generation', async () => {
    audio = installAudioStubs();
    const { rerender } = renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const element = video();
    const context = audio.contexts[0];
    media.calls.length = 0;

    act(() => {
      element.dispatchEvent(new Event('error'));
    });
    fireEvent.click(await screen.findByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(media.calls).toContain(`src:${STREAM}`));
    expect(video()).toBe(element);

    rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl="/api/movies/2/stream" />);
    await waitFor(() => expect(media.calls).toContain('src:/api/movies/2/stream'));

    expect(video(region('Heat'))).toBe(element);
    expect(audio.contexts).toHaveLength(1);
    expect(audio.sources).toHaveLength(1);
    expect(context.closed).toBe(false);

    await chooseBoost(250, 'Heat');
    await waitFor(() => expect(context.gains[0].gain.value).toBe(2.5));
    expect(audio.sources).toHaveLength(1);
  });

  it('keeps a live same-element binding when its hook reinitializes and unmounts', async () => {
    audio = installAudioStubs();
    renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const element = video();
    const context = audio.contexts[0];
    let fresh: ReturnType<typeof useBrowserPlayer> | null = null;

    const harness = render(
      <BoostHookHarness
        element={element}
        onReady={(controls) => {
          fresh = controls;
        }}
      />,
    );
    await act(async () => {
      expect(fresh).not.toBeNull();
      await (fresh as ReturnType<typeof useBrowserPlayer>).setBoost(220);
    });
    expect(context.gains[0].gain.value).toBe(2.2);

    harness.unmount();

    expect(element.isConnected).toBe(true);
    expect(context.closed).toBe(false);
    await chooseBoost(175);
    await waitFor(() => expect(context.gains[0].gain.value).toBe(1.75));
    expect(audio.sources).toHaveLength(1);
  });

  it('reuses the live binding when the hook module reloads on the same connected element', async () => {
    audio = installAudioStubs();
    renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const element = video();
    const context = audio.contexts[0];
    media.calls.length = 0;

    act(() => {
      element.dispatchEvent(new Event('error'));
    });
    fireEvent.click(await screen.findByRole('button', { name: retryLabel('Dune') }));
    await waitFor(() => expect(media.calls).toContain(`src:${STREAM}`));
    expect(video()).toBe(element);

    vi.resetModules();
    const reloaded = await import('./useBrowserPlayer');
    expect(reloaded.useBrowserPlayer).toBeDefined();
    type ReloadedControls = ReturnType<typeof reloaded.useBrowserPlayer>;
    let fresh: ReloadedControls | null = null;
    function ReloadedHarness({
      target,
      onReady,
    }: {
      target: HTMLVideoElement;
      onReady: (controls: ReloadedControls) => void;
    }) {
      const controls = reloaded.useBrowserPlayer({ streamUrl: STREAM, movieId: 1 });
      const latest = useRef(controls);
      const ready = useRef(onReady);
      useLayoutEffect(() => {
        latest.current = controls;
        ready.current = onReady;
      }, [controls, onReady]);
      useLayoutEffect(() => {
        latest.current.videoRef.current = target;
        ready.current(latest.current);
      }, [target]);
      return null;
    }
    const harness = render(
      <ReloadedHarness
        target={element}
        onReady={(controls) => {
          fresh = controls;
        }}
      />,
    );
    await act(async () => {
      expect(fresh).not.toBeNull();
      await (fresh as ReloadedControls).setBoost(220);
    });
    expect(element.isConnected).toBe(true);
    expect(audio.sources).toHaveLength(1);
    expect(audio.contexts).toHaveLength(1);
    expect(context.closed).toBe(false);
    expect(context.gains[0].gain.value).toBe(2.2);
    expect(audio.sources[0].connections).toEqual([context.gains[0]]);
    expect(context.gains[0].connections).toEqual([context.destination]);
    harness.unmount();
  });

  it('resets position and resumes playback when recovery follows a different movie', async () => {
    audio = installAudioStubs();
    const { rerender } = renderPlayer();
    await chooseBoost(200);
    await waitFor(() => expect(audio.sources).toHaveLength(1));
    const oldElement = video();
    setPlaybackContinuity(oldElement, {
      time: 73,
      paused: false,
      volume: 0.75,
      muted: false,
      rate: 1.25,
    });
    media.calls.length = 0;

    rerender(<BrowserPlayer title="Heat" movieId={2} streamUrl={UNVERIFIED_MATCHING_STREAM} />);
    await waitFor(() => expect(video(region('Heat'))).not.toBe(oldElement));
    const freshElement = video(region('Heat'));

    expect(freshElement.currentTime).toBe(0);
    media.setSeekable(freshElement, [[0, 120]]);
    fireEvent(freshElement, new Event('loadedmetadata'));

    expect(freshElement.currentTime).toBe(0);
    expect(media.calls).toContain('play');
  });
});

describe('DEV-593 US1 docked side panel geometry', () => {
  function playerFrame(title = 'Dune'): HTMLElement {
    const frame = region(title).querySelector('.browser-player-frame');
    if (!frame) throw new Error('expected the player frame');
    return frame as HTMLElement;
  }

  function stubPlayerWidth(width: number): void {
    const height = Math.round((width * 9) / 16);
    vi.spyOn(HTMLMediaElement.prototype, 'getBoundingClientRect').mockReturnValue({
      width,
      height,
      top: 0,
      left: 0,
      right: width,
      bottom: height,
      x: 0,
      y: 0,
      toJSON: () => ({}),
    } as DOMRect);
  }

  async function measure(): Promise<void> {
    await act(async () => {
      window.dispatchEvent(new Event('resize'));
    });
  }

  it('renders the panel inside the player frame beside the control bar', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    expect(playerFrame().contains(surface)).toBe(true);
    expect(playerFrame().querySelector('media-control-bar')).not.toBeNull();
    expect(surface.closest('media-controller')).not.toBeNull();
  });

  it('carries the docked layout hook on the panel', async () => {
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();

    expect(surface).toHaveAttribute('data-panel-layout', 'docked');
    expect(surface.className).toContain('subtitle-panel-docked');
  });

  it('carries the right-column width rule above about 36rem', async () => {
    stubPlayerWidth(1024);
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    await measure();

    await waitFor(() => expect(surface).toHaveAttribute('data-panel-width', 'right'));
    expect(surface).toHaveAttribute('data-panel-layout', 'docked');
  });

  it('carries the full-player-width rule below about 36rem', async () => {
    stubPlayerWidth(480);
    renderPlayer();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    await measure();

    await waitFor(() => expect(surface).toHaveAttribute('data-panel-width', 'full'));
    expect(surface.className).toContain('subtitle-panel-full');
  });
});

describe('DEV-593 US2 find subtitles popup shell (Group A)', () => {
  const YEAR = 2021;
  const DIALOG_TITLE = `${FIND_SUBTITLES_COPY} · Dune (2021)`;

  function frame(title = 'Dune'): HTMLElement {
    const element = region(title).querySelector('.browser-player-frame');
    if (!element) throw new Error('expected the player frame');
    return element as HTMLElement;
  }

  function findMoreButton(): HTMLButtonElement {
    return screen.getByRole('button', { name: SUBTITLE_FIND_MORE_COPY }) as HTMLButtonElement;
  }

  async function openFind(): Promise<HTMLElement> {
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    await within(surface).findByRole('button', { name: SUBTITLE_FIND_MORE_COPY });
    fireEvent.click(findMoreButton());
    return screen.findByRole('dialog', { name: DIALOG_TITLE });
  }

  function playerState(): { paused: boolean; time: number } {
    return { paused: video().paused, time: video().currentTime };
  }

  it('renders the popup inside the player boundary with the FR-010 title', async () => {
    renderPlayer({ year: YEAR });
    const dialog = await openFind();

    expect(frame().contains(dialog)).toBe(true);
    expect(dialog.closest('media-controller')).not.toBeNull();
    expect(dialog).toHaveAttribute('aria-modal', 'true');
    expect(dialog.className).toContain('find-subtitles-dialog');
    expect(within(dialog).getByRole('heading', { name: DIALOG_TITLE })).toBeInTheDocument();
    // The CC panel stays open and rendered behind the popup.
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByRole('tablist')).toBeInTheDocument();
  });

  it('moves focus inside the popup and keeps Tab contained there', async () => {
    renderPlayer({ year: YEAR });
    const dialog = await openFind();

    await waitFor(() => expect(dialog.contains(document.activeElement)).toBe(true));

    const close = within(dialog).getByRole('button', { name: FIND_SUBTITLES_CLOSE_LABEL });
    close.focus();
    fireEvent.keyDown(close, { key: 'Tab' });
    expect(dialog.contains(document.activeElement)).toBe(true);

    fireEvent.keyDown(document.activeElement ?? close, { key: 'Tab', shiftKey: true });
    expect(dialog.contains(document.activeElement)).toBe(true);
  });

  it('dismisses from the close button, returns focus to Find more subtitles and leaves playback alone', async () => {
    renderPlayer({ year: YEAR });
    await settlePlayback();
    const dialog = await openFind();
    video().currentTime = 42;
    const before = playerState();
    media.calls.length = 0;

    fireEvent.click(within(dialog).getByRole('button', { name: FIND_SUBTITLES_CLOSE_LABEL }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(findMoreButton()).toHaveFocus();
    expect(media.calls).toEqual([]);
    expect(playerState()).toEqual(before);
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByRole('tablist')).toBeInTheDocument();
  });

  it('dismisses on Escape without requesting a fullscreen exit and returns focus to Find more subtitles', async () => {
    const exitFullscreen = vi.fn().mockResolvedValue(undefined);
    const descriptor = Object.getOwnPropertyDescriptor(document, 'fullscreenElement');
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => region(),
    });
    Object.defineProperty(document, 'exitFullscreen', {
      configurable: true,
      value: exitFullscreen,
    });

    renderPlayer({ year: YEAR });
    await settlePlayback();
    const dialog = await openFind();
    video().currentTime = 12;
    const before = playerState();
    media.calls.length = 0;

    fireEvent.keyDown(document.activeElement ?? dialog, { key: 'Escape' });

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(exitFullscreen).not.toHaveBeenCalled();
    expect(findMoreButton()).toHaveFocus();
    expect(media.calls).toEqual([]);
    expect(playerState()).toEqual(before);
    expect(screen.getByRole('tablist')).toBeInTheDocument();

    if (descriptor) {
      Object.defineProperty(document, 'fullscreenElement', descriptor);
    }
    Reflect.deleteProperty(document, 'exitFullscreen');
  });

  it('dismisses on an outside pointer and consumes that pointer before the player handling', async () => {
    renderPlayer({ year: YEAR });
    await settlePlayback();
    const dialog = await openFind();
    video().currentTime = 7;
    const before = playerState();
    media.calls.length = 0;
    const backdrop = dialog.parentElement;
    if (!backdrop) throw new Error('expected the popup backdrop');

    const notConsumed = fireEvent.pointerDown(backdrop);

    expect(notConsumed).toBe(false);
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(findMoreButton()).toHaveFocus();
    expect(media.calls).toEqual([]);
    expect(playerState()).toEqual(before);
    // The dismissing pointer never reached the document-level panel dismissal.
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByRole('tablist')).toBeInTheDocument();
  });

  it('dismisses once through the common path when fullscreen ends with the popup open', async () => {
    let current: Element | null = null;
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => current,
    });

    renderPlayer({ year: YEAR });
    await settlePlayback();
    await openFind();
    video().currentTime = 33;
    const before = playerState();
    media.calls.length = 0;
    const focusSpy = vi.spyOn(findMoreButton(), 'focus');

    current = region();
    document.dispatchEvent(new Event('fullscreenchange'));
    current = null;
    document.dispatchEvent(new Event('fullscreenchange'));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(focusSpy).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('tablist')).toBeInTheDocument();
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(media.calls).toEqual([]);
    expect(playerState()).toEqual(before);

    Reflect.deleteProperty(document, 'fullscreenElement');
  });

  it('DEV-593 dismisses the popup on a native fullscreen exit entered before the popup opened', async () => {
    let current: Element | null = null;
    Object.defineProperty(document, 'fullscreenElement', {
      configurable: true,
      get: () => current,
    });

    renderPlayer({ year: YEAR });
    await settlePlayback();
    // Real-world order: native fullscreen first, then the CC panel and the popup with
    // search renders between entering and exiting. No keydown reaches the page on exit.
    current = region();
    document.dispatchEvent(new Event('fullscreenchange'));
    await openFind();
    video().currentTime = 33;
    const before = playerState();
    media.calls.length = 0;
    const focusSpy = vi.spyOn(findMoreButton(), 'focus');

    current = null;
    document.dispatchEvent(new Event('fullscreenchange'));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(focusSpy).toHaveBeenCalledTimes(1);
    expect(findMoreButton()).toHaveFocus();
    expect(screen.getByRole('tablist')).toBeInTheDocument();
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(media.calls).toEqual([]);
    expect(playerState()).toEqual(before);

    Reflect.deleteProperty(document, 'fullscreenElement');
  });

  it('carries the ~90 percent / ~64rem / ~85 percent sizing hook', async () => {
    renderPlayer({ year: YEAR });
    const dialog = await openFind();

    expect(dialog).toHaveAttribute('data-find-dialog-size', 'standard');
    expect(dialog).toHaveAttribute('data-find-dialog-layout', 'in-player');
  });

  it('carries the narrow-player fill hook below about 36rem', async () => {
    const width = 480;
    const height = Math.round((width * 9) / 16);
    vi.spyOn(HTMLMediaElement.prototype, 'getBoundingClientRect').mockReturnValue({
      width,
      height,
      top: 0,
      left: 0,
      right: width,
      bottom: height,
      x: 0,
      y: 0,
      toJSON: () => ({}),
    } as DOMRect);

    renderPlayer({ year: YEAR });
    const dialog = await openFind();
    await act(async () => {
      window.dispatchEvent(new Event('resize'));
    });

    await waitFor(() => expect(dialog).toHaveAttribute('data-find-dialog-size', 'narrow'));
  });
});

describe('DEV-593 US2 popup hotkey arbitration (Group B)', () => {
  const DIALOG_TITLE = `${FIND_SUBTITLES_COPY} · Dune (2021)`;

  async function openFind(): Promise<HTMLElement> {
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    await within(surface).findByRole('button', { name: SUBTITLE_FIND_MORE_COPY });
    fireEvent.click(screen.getByRole('button', { name: SUBTITLE_FIND_MORE_COPY }));
    return screen.findByRole('dialog', { name: DIALOG_TITLE });
  }

  it('keeps Space on a shell control from pausing and arrow keys from seeking', async () => {
    renderPlayer({ year: 2021 });
    await settlePlayback();
    media.setSeekable(video(), [[0, 100]]);
    await openFind();
    const shellClose = screen.getByRole('button', { name: CLOSE_SUBTITLES_PANEL_LABEL });
    media.calls.length = 0;
    shellClose.focus();

    fireEvent.keyDown(shellClose, { key: ' ' });
    fireEvent.keyUp(shellClose, { key: ' ' });
    await new Promise((resolve) => setTimeout(resolve, 20));

    expect(media.calls).toEqual([]);
    expect(video().paused).toBe(false);

    fireEvent.keyDown(shellClose, { key: 'ArrowRight' });
    expect(video().currentTime).toBe(0);
    fireEvent.keyDown(shellClose, { key: 'ArrowLeft' });
    expect(video().currentTime).toBe(0);
    expect(screen.getByRole('dialog', { name: DIALOG_TITLE })).toBeInTheDocument();
  });
});

describe('DEV-593 US3 result-row hotkey arbitration (Group B rebound)', () => {
  const DIALOG_TITLE = `${FIND_SUBTITLES_COPY} · Dune (2021)`;

  async function openFindWithRows(): Promise<HTMLElement> {
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    await within(surface).findByRole('button', { name: SUBTITLE_FIND_MORE_COPY });
    fireEvent.click(screen.getByRole('button', { name: SUBTITLE_FIND_MORE_COPY }));
    const dialog = await screen.findByRole('dialog', { name: DIALOG_TITLE });
    await within(dialog).findAllByRole('checkbox');
    return dialog;
  }

  it('toggles the focused result checkbox with Space instead of pausing and never seeks with arrows', async () => {
    renderPlayer({ year: 2021 });
    await settlePlayback();
    media.setSeekable(video(), [[0, 100]]);
    const dialog = await openFindWithRows();
    const checkbox = within(dialog).getAllByRole('checkbox')[0] as HTMLInputElement;
    media.calls.length = 0;
    checkbox.focus();
    expect(checkbox).not.toBeChecked();

    fireEvent.keyDown(checkbox, { key: ' ' });
    fireEvent.keyUp(checkbox, { key: ' ' });

    expect(within(dialog).getAllByRole('checkbox')[0]).toBeChecked();
    expect(media.calls).toEqual([]);
    expect(video().paused).toBe(false);

    fireEvent.keyDown(checkbox, { key: 'ArrowRight' });
    expect(video().currentTime).toBe(0);
    fireEvent.keyDown(checkbox, { key: 'ArrowLeft' });
    expect(video().currentTime).toBe(0);
    expect(screen.getByRole('dialog', { name: DIALOG_TITLE })).toBeInTheDocument();
  });
});

describe('DEV-593 US4 serial batch at the player boundary', () => {
  const DIALOG_TITLE = `${FIND_SUBTITLES_COPY} · Dune (2021)`;
  const SEARCH_BODY = {
    candidates: [
      {
        candidateId: 'us4-one',
        language: 'pt-BR',
        releaseName: 'Row-ONE',
        matchPercent: 96,
        downloadCount: 12,
        providerId: 'Provider-A',
        hashMatch: false,
      },
      {
        candidateId: 'us4-two',
        language: 'pt-BR',
        releaseName: 'Row-TWO',
        matchPercent: 90,
        downloadCount: 10,
        providerId: 'Provider-A',
        hashMatch: false,
      },
    ],
    quota: { remainingDownloads: 5, resetAtUtc: null },
    downloadAvailability: { enabled: true, reason: '' },
    providers: [
      {
        providerId: 'Provider-A',
        state: 'ok',
        reason: 'ok',
        quota: { remainingDownloads: 5, resetAtUtc: null },
      },
    ],
  } as const;

  function trackFor(candidateId: string) {
    return {
      id: `published-${candidateId}`,
      label: `Published ${candidateId}`,
      language: 'pt-BR',
      isDefault: false,
      provider: null,
      releaseName: null,
    };
  }

  it('keeps the video playing and activates the first successful row with its captions', async () => {
    const downloads: string[] = [];
    const published = SEARCH_BODY.candidates.map((candidate) => trackFor(candidate.candidateId));
    server.use(
      http.get('*/api/movies/:id/subtitles/search', () => HttpResponse.json(SEARCH_BODY)),
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json(published)),
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloads.push(body.candidateId);
        return HttpResponse.json(
          { track: trackFor(body.candidateId), quota: { remainingDownloads: 4, resetAtUtc: null } },
          { status: 201 },
        );
      }),
    );

    renderPlayer({ year: 2021 });
    await settlePlayback();
    fireEvent.click(ccTrigger());
    await openPanel();
    fireEvent.click(screen.getByRole('button', { name: SUBTITLE_FIND_MORE_COPY }));
    const dialog = await screen.findByRole('dialog', { name: DIALOG_TITLE });
    const checkboxes = await within(dialog).findAllByRole('checkbox');
    media.calls.length = 0;

    fireEvent.click(checkboxes[0]);
    fireEvent.click(checkboxes[1]);
    fireEvent.click(within(dialog).getByRole('button', { name: `${DOWNLOAD_COUNT_PREFIX} 2` }));

    await waitFor(() => expect(downloads).toEqual(['us4-one', 'us4-two']));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(video().paused).toBe(false);
    expect(media.calls).not.toContain('pause');

    const selected = Array.from(region().querySelectorAll('[role="radio"]')).filter(
      (radio) => radio.getAttribute('aria-checked') === 'true',
    );
    expect(selected.map((radio) => radio.getAttribute('aria-label'))).toEqual([published[0].label]);
    expect(region().querySelector('track[data-track-id="published-us4-one"]')).not.toBeNull();
  });
});

describe('DEV-593 US5 windowed Escape against a still-open dialog', () => {
  const DIALOG_TITLE = `${FIND_SUBTITLES_COPY} · Dune (2021)`;
  const SEARCH_BODY = {
    candidates: [
      {
        candidateId: 'us5-one',
        language: 'pt-BR',
        releaseName: 'Row-ONE',
        matchPercent: 96,
        downloadCount: 12,
        providerId: 'Provider-A',
        hashMatch: false,
      },
      {
        candidateId: 'us5-two',
        language: 'pt-BR',
        releaseName: 'Row-TWO',
        matchPercent: 90,
        downloadCount: 10,
        providerId: 'Provider-A',
        hashMatch: false,
      },
    ],
    quota: { remainingDownloads: 5, resetAtUtc: null },
    downloadAvailability: { enabled: true, reason: '' },
    providers: [
      {
        providerId: 'Provider-A',
        state: 'ok',
        reason: 'ok',
        quota: { remainingDownloads: 5, resetAtUtc: null },
      },
    ],
  };

  function trackFor(candidateId: string) {
    return {
      id: `published-${candidateId}`,
      label: `Published ${candidateId}`,
      language: 'pt-BR',
      isDefault: false,
      provider: null,
      releaseName: null,
    };
  }

  /** The separate, distinct proof from the all-success auto-close case (FR-025, FR-030). */
  it('keeps the popup open after a partial failure and dismisses it with a page Escape', async () => {
    const exitFullscreen = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(document, 'exitFullscreen', {
      configurable: true,
      value: exitFullscreen,
    });
    const downloads: string[] = [];
    server.use(
      http.get('*/api/movies/:id/subtitles/search', () => HttpResponse.json(SEARCH_BODY)),
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json([trackFor('us5-one')])),
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloads.push(body.candidateId);
        if (body.candidateId === 'us5-two') {
          return HttpResponse.json(
            { status: 502, reason: 'provider_unavailable' },
            { status: 502, headers: { 'Content-Type': 'application/problem+json' } },
          );
        }
        return HttpResponse.json(
          { track: trackFor(body.candidateId), quota: { remainingDownloads: 4, resetAtUtc: null } },
          { status: 201 },
        );
      }),
    );

    renderPlayer({ year: 2021 });
    await settlePlayback();
    fireEvent.click(ccTrigger());
    const surface = await openPanel();
    await within(surface).findByRole('button', { name: SUBTITLE_FIND_MORE_COPY });
    fireEvent.click(screen.getByRole('button', { name: SUBTITLE_FIND_MORE_COPY }));
    const dialog = await screen.findByRole('dialog', { name: DIALOG_TITLE });
    const checkboxes = await within(dialog).findAllByRole('checkbox');
    video().currentTime = 42;

    fireEvent.click(checkboxes[0]);
    fireEvent.click(checkboxes[1]);
    fireEvent.click(within(dialog).getByRole('button', { name: `${DOWNLOAD_COUNT_PREFIX} 2` }));

    await waitFor(() => expect(downloads).toEqual(['us5-one', 'us5-two']));
    // FR-025: the failed row keeps the popup open until an explicit dismissal.
    await waitFor(() => expect(within(dialog).getAllByText(/^Failed/).length).toBeGreaterThan(0));
    expect(screen.getByRole('dialog', { name: DIALOG_TITLE })).toBe(dialog);

    const before = { paused: video().paused, time: video().currentTime };
    media.calls.length = 0;

    fireEvent.keyDown(document.activeElement ?? region(), { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(screen.getByRole('button', { name: SUBTITLE_FIND_MORE_COPY })).toHaveFocus();
    expect(exitFullscreen).not.toHaveBeenCalled();
    expect(media.calls).toEqual([]);
    expect({ paused: video().paused, time: video().currentTime }).toEqual(before);
    expect(ccTrigger()).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByRole('tablist')).toBeInTheDocument();

    Reflect.deleteProperty(document, 'exitFullscreen');
  });
});
