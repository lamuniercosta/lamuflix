import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { components } from '../../api/types';
import { installMediaStubs, type MediaStubHandle } from '../../test/mediaElement';
import { server } from '../../test/server';
import BrowserPlayer from './BrowserPlayer';
import { playerRegionLabel } from './playerCopy';
import { SUBTITLES_LABEL, subtitlePanelLabel } from './subtitleCopy';
import { createFakeCueList, fakeCues } from './subtitleTestDoubles';
import { subtitleDelayKey } from './subtitlePreferences';

type SubtitleTrackDto = components['schemas']['SubtitleTrackDto'];

const PLAYLIST = '#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-ENDLIST\n';
const TRACK: SubtitleTrackDto = {
  id: 'token-en',
  label: 'English',
  language: 'en',
  isDefault: true,
  provider: null,
  releaseName: null,
};
const VTT =
  'WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nFirst line\n\n00:00:04.000 --> 00:00:05.000\nThird line\n';

vi.mock('./hlsAdapter', () => ({
  attachHlsPlaylist: vi.fn(async () => ({ destroy: vi.fn() })),
}));

let media: MediaStubHandle;
let trackDescriptor: PropertyDescriptor | undefined;

function region(): HTMLElement {
  return screen.getByRole('region', { name: playerRegionLabel('Dune') });
}

function video(): HTMLVideoElement {
  const element = region().querySelector('video');
  if (!element) throw new Error('expected a video element');
  return element;
}

function captions(): string[] {
  const overlay = region().querySelector<HTMLElement>(
    '[data-testid="caption-overlay"]:not([data-surface="preview"])',
  );
  if (!overlay) return [];
  return Array.from(overlay.querySelectorAll<HTMLElement>('[data-testid="caption-box"]')).map(
    (node) => node.textContent ?? '',
  );
}

async function moveTo(time: number): Promise<void> {
  await act(async () => {
    video().currentTime = time;
    video().dispatchEvent(new Event('timeupdate'));
  });
}

beforeEach(() => {
  media = installMediaStubs();
  window.localStorage.clear();
  window.localStorage.setItem(subtitleDelayKey(1, TRACK.id) ?? '', '100');
  trackDescriptor = Object.getOwnPropertyDescriptor(HTMLTrackElement.prototype, 'track');
  Object.defineProperty(HTMLTrackElement.prototype, 'track', {
    configurable: true,
    get() {
      return createFakeCueList(fakeCues());
    },
  });
  server.use(
    http.get('*/api/movies/:id/stream/hls/index.m3u8', () => new HttpResponse(PLAYLIST)),
    http.get('*/api/movies/:id/subtitles', () => HttpResponse.json([TRACK])),
    http.get('*/api/movies/:id/subtitles/:trackId/content', () => new HttpResponse(VTT)),
  );
});

afterEach(() => {
  media.restore();
  if (trackDescriptor) Object.defineProperty(HTMLTrackElement.prototype, 'track', trackDescriptor);
  vi.restoreAllMocks();
});

describe('HLS subtitle timing', () => {
  it('keeps the saved subtitle delay after a seek on the hls.js path', async () => {
    render(<BrowserPlayer title="Dune" movieId={1} streamUrl="/api/movies/1/stream" />);
    await waitFor(() => expect(video().querySelector('track')).not.toBeNull());

    fireEvent.click(within(region()).getByRole('button', { name: SUBTITLES_LABEL }));
    const panel = await screen.findByRole('region', { name: subtitlePanelLabel('Dune') });
    const group = await within(panel).findByRole('radiogroup');
    fireEvent.click(within(group).getByRole('radio', { name: 'English' }));
    await waitFor(() =>
      expect(group.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe(
        'English',
      ),
    );

    await moveTo(1.05);
    expect(captions()).toEqual([]);
    await moveTo(1.15);
    expect(captions()).toEqual(['First line']);

    await act(async () => {
      video().currentTime = 4;
      video().dispatchEvent(new Event('seeking'));
      video().dispatchEvent(new Event('seeked'));
      video().dispatchEvent(new Event('timeupdate'));
    });
    expect(captions()).toEqual([]);
    await moveTo(4.15);
    expect(captions()).toEqual(['Third line']);
  });
});
