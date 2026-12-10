import {
  act,
  fireEvent,
  render,
  renderHook,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ComponentProps } from 'react';
import BrowserPlayer from './BrowserPlayer';
import { playerRegionLabel } from './playerCopy';
import {
  CLOSE_SUBTITLES_PANEL_LABEL,
  SUBTITLES_LABEL,
  SUBTITLES_OFF_COPY,
  SUBTITLES_OPTIONS_LABEL,
  SUBTITLE_ADD_LANGUAGE_LABEL,
  SUBTITLE_BATCH_DONE_COPY,
  SUBTITLE_BATCH_EXPIRED_COPY,
  SUBTITLE_BATCH_FAILED_COPY,
  SUBTITLE_BATCH_WAITING_COPY,
  SUBTITLE_CHOOSE_LANGUAGE_COPY,
  SUBTITLE_DELAY_LABEL,
  SUBTITLE_LANGUAGE_LABEL,
  SUBTITLE_NO_RESULTS_COPY,
  SUBTITLE_PROVIDER_FAILURE_COPY,
  SUBTITLE_PROVIDER_SUMMARY_LABEL,
  SUBTITLE_QUOTA_REACHED_COPY,
  SUBTITLE_QUOTA_UNAVAILABLE_COPY,
  SUBTITLE_READ_ONLY_COPY,
  SUBTITLE_SEARCH_FAILURE_COPY,
  SUBTITLE_SEARCH_INCOMPLETE_COPY,
  SUBTITLE_SEARCH_RATE_LIMITED_COPY,
  subtitleGroupHeading,
  subtitlePanelLabel,
  subtitleRetryLanguageLabel,
  subtitleSelectLabel,
  subtitleSelectCandidateLabel,
  subtitleSelectedCountCopy,
  subtitleSelectedSpendCopy,
} from './subtitleCopy';
import {
  FIND_SUBTITLES_COPY,
  SUBTITLE_FIND_MORE_COPY,
  SUBTITLE_NO_TRACKS_COPY,
} from './SubtitlesTab';
import {
  BATCH_PROGRESS_UNIT,
  DETAILS_LABEL,
  DOWNLOAD_AND_PLAY_COPY,
  DOWNLOAD_COUNT_PREFIX,
  EXACT_FILE_COPY,
  ON_THIS_MOVIE_COPY,
  OUT_OF_QUOTA_COPY,
} from './FindSubtitlesDialog';

/** FR-022: `Download and play` for one row, `Download n` for more. */
function downloadLabel(count: number): string {
  return count === 1 ? DOWNLOAD_AND_PLAY_COPY : `${DOWNLOAD_COUNT_PREFIX} ${count}`;
}

/** FR-023: how far the serial batch has got. */
function batchProgressCopy(done: number, total: number): string {
  return `${done} of ${total} ${BATCH_PROGRESS_UNIT}`;
}

const RESULT_COLUMNS = ['Tick', 'Release', 'Match', 'Downloads', 'Provider'];
import { server } from '../../test/server';
import { installMediaStubs, type MediaStubHandle } from '../../test/mediaElement';
import type { components } from '../../api/types';
import { client } from '../../api/client';
import { useSubtitlePlayback } from './useSubtitlePlayback';
import ApiFailureToastHost from '../../ui/ApiFailureToastHost';
import { apiFailureToastQueue, type ApiFailureToastQueue } from '../../ui/apiFailureToastQueue';

type SubtitleLanguagesResponse = components['schemas']['SubtitleLanguagesResponse'];
type SubtitleSearchResponse = components['schemas']['SubtitleSearchResponse'];
type SubtitleDownloadResponse = components['schemas']['SubtitleDownloadResponse'];
type SubtitleTrackDto = components['schemas']['SubtitleTrackDto'];
type SubtitleProviderOutcome = components['schemas']['SubtitleProviderOutcomeDto'];
type ProviderSettledEvent = components['schemas']['SubtitleProviderSettledEventDto'];
type SearchCompletedEvent = components['schemas']['SubtitleSearchStreamCompletedDto'];

const CATALOG: SubtitleLanguagesResponse = {
  defaultLanguage: 'pt-BR',
  languages: [
    { code: 'pt-BR', englishName: 'Portuguese (BR)', nativeName: 'Português (BR)' },
    { code: 'en', englishName: 'English', nativeName: 'English' },
  ],
  preferredLanguageCodes: ['pt-BR'],
};

const EMPTY_DEFAULT_CATALOG: SubtitleLanguagesResponse = {
  defaultLanguage: null,
  languages: CATALOG.languages,
  preferredLanguageCodes: [],
};

const TRACKS: SubtitleTrackDto[] = [
  {
    id: 'token-pt',
    label: 'Dune (2021)-pt-BR',
    language: 'pt-BR',
    isDefault: true,
    provider: null,
    releaseName: null,
  },
  {
    id: 'token-pt-1',
    label: 'Dune (2021)-pt-BR(1)',
    language: 'pt-BR',
    isDefault: false,
    provider: null,
    releaseName: null,
  },
];

const SEARCH: SubtitleSearchResponse = {
  candidates: [
    {
      candidateId: 'cand-96',
      language: 'pt-BR',
      releaseName: 'Dune.2021.1080p.BluRay.x264-GROUP',
      matchPercent: 96,
      downloadCount: 1204,
      providerId: 'OpenSubtitles',
      hashMatch: false,
    },
    {
      candidateId: 'cand-82',
      language: 'pt-BR',
      releaseName: 'Dune.2021.WEB-DL.H264-OTHER',
      matchPercent: 82,
      downloadCount: 860,
      providerId: 'OpenSubtitles',
      hashMatch: false,
    },
    {
      candidateId: 'cand-41',
      language: 'pt-BR',
      releaseName: 'Dune.2021.HDCAM-LOW',
      matchPercent: 41,
      downloadCount: 12,
      providerId: 'OpenSubtitles',
      hashMatch: false,
    },
  ],
  quota: { remainingDownloads: 98, resetAtUtc: '2026-03-04T14:32:00+00:00' },
  downloadAvailability: { enabled: true, reason: '' },
  providers: [
    {
      providerId: 'OpenSubtitles',
      state: 'ok',
      reason: 'ok',
      quota: { remainingDownloads: 98, resetAtUtc: '2026-03-04T14:32:00+00:00' },
    },
  ],
};

const DOWNLOADED: SubtitleDownloadResponse = {
  track: {
    id: 'token-new',
    label: 'Dune (2021)-pt-BR(2)',
    language: 'pt-BR',
    isDefault: false,
    provider: null,
    releaseName: null,
  },
  quota: { remainingDownloads: 97, resetAtUtc: '2026-03-04T14:32:00+00:00' },
};

const RELOADED_DOWNLOADED: SubtitleTrackDto = {
  ...DOWNLOADED.track,
  label: 'Dune (2021)-pt-BR(2) relabeled',
};

const VTT = 'WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nHello.\n';

let media: MediaStubHandle;
let catalogRequests = 0;
let searchQueries: string[] = [];
let searchAcceptHeaders: (string | null)[] = [];
let downloadBodies: unknown[] = [];
let trackListRequests: string[] = [];
let owned: string[] = [];

function renderPlayer(props: Partial<ComponentProps<typeof BrowserPlayer>> = {}) {
  const view = render(
    <BrowserPlayer title="Dune" movieId={1} streamUrl="/api/movies/1/stream" {...props} />,
  );
  const trigger = within(region()).getByRole('button', { name: SUBTITLES_LABEL });
  if (trigger.getAttribute('aria-expanded') !== 'true') fireEvent.click(trigger);
  return view;
}

/** DEV-593 FR-009: the acquisition surfaces live in the Find subtitles popup. */
function openFindDialog(): void {
  fireEvent.click(within(region()).getByRole('button', { name: SUBTITLE_FIND_MORE_COPY }));
}

function findDialog(): HTMLElement {
  return screen.getByRole('dialog', { name: /^Find subtitles/ }) as HTMLElement;
}

/** Settles every open language group, replacing the removed tab-level status line. */
async function readyPopup(): Promise<void> {
  await waitFor(() => {
    const groups = Array.from(findDialog().querySelectorAll('[data-group-status]'));
    expect(groups.length).toBeGreaterThan(0);
    expect(groups.every((group) => group.getAttribute('data-group-status') !== 'searching')).toBe(
      true,
    );
  });
}

function openDetails(): void {
  fireEvent.click(within(findDialog()).getByRole('button', { name: DETAILS_LABEL }));
}

function resultCheckbox(releaseName: string): HTMLInputElement {
  return within(findDialog()).getByRole('checkbox', {
    name: subtitleSelectCandidateLabel(releaseName),
  }) as HTMLInputElement;
}

/**
 * DEV-593 FR-022–FR-023: the serial batch replaced the per-row Get button, so one row is
 * downloaded by ticking it and submitting the one-row batch.
 */
function downloadSubmit(): HTMLElement {
  return within(findDialog()).getByRole('button', { name: /^(Download and play|Download \d+)$/ });
}

function downloadRow(releaseName: string): void {
  fireEvent.click(resultCheckbox(releaseName));
  fireEvent.click(downloadSubmit());
}

/** FR-023: the result row a candidate lives on inside the popup table. */
function popupRow(releaseName: string): HTMLElement {
  const row = within(findDialog()).getByText(releaseName).closest('tr');
  if (!(row instanceof HTMLElement)) throw new Error(`No popup row for ${releaseName}`);
  return row;
}

/** Opens the popup and settles every group, replacing the removed tab-level status gate. */
async function openResults(): Promise<void> {
  openFindDialog();
  await readyPopup();
}

function groupFor(code: string): HTMLElement {
  const group = findDialog().querySelector<HTMLElement>(`[data-language="${code}"]`);
  if (!group) throw new Error(`No language group for ${code}`);
  return group;
}

function region(title = 'Dune'): HTMLElement {
  return screen.getByRole('region', { name: playerRegionLabel(title) });
}

function languageSelect(): HTMLSelectElement {
  return within(findDialog()).getByLabelText(SUBTITLE_LANGUAGE_LABEL) as HTMLSelectElement;
}

function serveCatalog(body: SubtitleLanguagesResponse = CATALOG) {
  server.use(
    http.get('*/api/subtitles/languages', () => {
      catalogRequests += 1;
      return HttpResponse.json(body, { status: 200 });
    }),
  );
}

function serveTracks(next: SubtitleTrackDto[] = TRACKS) {
  server.use(
    http.get('*/api/movies/:id/subtitles', ({ params }) => {
      trackListRequests.push(String(params.id));
      return HttpResponse.json(next, { status: 200 });
    }),
  );
  server.use(
    http.get(
      '*/api/movies/:id/subtitles/:trackId/content',
      () =>
        new HttpResponse(VTT, {
          status: 200,
          headers: { 'Content-Type': 'text/vtt; charset=utf-8' },
        }),
    ),
  );
}

const SSE_HEADERS = { 'Content-Type': 'text/event-stream' };

function sleep(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function sseFrame(event: string, data: unknown): string {
  return `event: ${event}\ndata: ${JSON.stringify(data)}\n\n`;
}

function settledFrame(
  body: SubtitleSearchResponse,
  language: string,
  provider: SubtitleProviderOutcome = body.providers[0] ?? {
    providerId: 'OpenSubtitles',
    state: 'ok',
    reason: 'ok',
    quota: body.quota,
  },
  candidates = body.candidates,
): string {
  const event: ProviderSettledEvent = {
    provider,
    candidates: candidates.map((candidate) => ({ ...candidate, language })),
    downloadAvailability: body.downloadAvailability,
  };
  return sseFrame('providerSettled', event);
}

function completedFrame(count = 1): string {
  const event: SearchCompletedEvent = { settledProviderCount: count };
  return sseFrame('searchCompleted', event);
}

function streamResponse(chunks: readonly string[]): HttpResponse<ReadableStream<Uint8Array>> {
  const encoder = new TextEncoder();
  const body = new ReadableStream<Uint8Array>({
    start(controller) {
      for (const chunk of chunks) controller.enqueue(encoder.encode(chunk));
      controller.close();
    },
  });
  return new HttpResponse(body, { status: 200, headers: SSE_HEADERS });
}

function languageScopedBody(
  body: SubtitleSearchResponse,
  language: string,
): SubtitleSearchResponse {
  if (language === 'pt-BR' || language === '') return body;
  return {
    ...body,
    candidates: body.candidates.map((candidate) => ({
      ...candidate,
      candidateId: `${candidate.candidateId}-${language}`,
      language,
      releaseName: `${candidate.releaseName}-${language}`,
    })),
  };
}

function serveSearch(body: SubtitleSearchResponse = SEARCH, delayMs = 0) {
  server.use(
    http.get('*/api/movies/:id/subtitles/search', async ({ request }) => {
      const language = new URL(request.url).searchParams.get('language') ?? '';
      searchQueries.push(language);
      searchAcceptHeaders.push(request.headers.get('accept'));
      if (delayMs > 0) await sleep(delayMs);
      const scoped = languageScopedBody(body, language);
      return streamResponse([settledFrame(scoped, language), completedFrame(1)]);
    }),
  );
}

function serveSearchProblem(status: number, problem: Record<string, unknown>) {
  server.use(
    http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
      searchAcceptHeaders.push(request.headers.get('accept'));
      return HttpResponse.json(problem, {
        status,
        headers: { 'Content-Type': 'application/problem+json' },
      });
    }),
  );
}

function serveDownload(
  body: SubtitleDownloadResponse = DOWNLOADED,
  options: { delayMs?: number } = {},
) {
  server.use(
    http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
      downloadBodies.push(await request.json());
      if (options.delayMs) await new Promise((resolve) => setTimeout(resolve, options.delayMs));
      return HttpResponse.json(body, { status: 201 });
    }),
  );
}

function serveDownloadProblem(status: number, problem: Record<string, unknown>) {
  server.use(
    http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
      downloadBodies.push(await request.json());
      return HttpResponse.json(problem, {
        status,
        headers: { 'Content-Type': 'application/problem+json' },
      });
    }),
  );
}

function retryGroup(code: string): HTMLElement {
  return within(findDialog()).getByRole('button', { name: subtitleRetryLanguageLabel(code) });
}

function languageGroup(code: string): HTMLElement {
  return groupFor(code);
}

beforeEach(() => {
  media = installMediaStubs();
  catalogRequests = 0;
  searchQueries = [];
  searchAcceptHeaders = [];
  downloadBodies = [];
  trackListRequests = [];
  owned = [];
  serveCatalog();
  serveTracks();
  serveSearch();
  serveDownload();

  let counter = 0;
  Object.defineProperty(URL, 'createObjectURL', {
    configurable: true,
    value: vi.fn(() => {
      counter += 1;
      const url = `blob:owned-${counter}`;
      owned.push(url);
      return url;
    }),
  });
  Object.defineProperty(URL, 'revokeObjectURL', {
    configurable: true,
    value: vi.fn((url: string) => {
      owned = owned.filter((candidate) => candidate !== url);
    }),
  });
});

afterEach(() => {
  Reflect.deleteProperty(URL, 'createObjectURL');
  Reflect.deleteProperty(URL, 'revokeObjectURL');
  media.restore();
  vi.restoreAllMocks();
});

describe('subtitle language search', () => {
  it('defaults to the first preferred language from the catalog and searches it', async () => {
    renderPlayer();
    openFindDialog();

    await waitFor(() => expect(languageSelect().value).toBe('pt-BR'));
    expect(Array.from(languageSelect().options).map((option) => option.textContent)).toEqual([
      'Portuguese (BR) — Português (BR)',
      'English — English',
    ]);
    await waitFor(() => expect(searchQueries).toEqual(['pt-BR']));
    // Two catalog reads: the popup search catalog and the panel language-name lookup.
    expect(catalogRequests).toBe(2);
  });

  it('prompts for a language and does not search when the catalog default is null', async () => {
    serveCatalog(EMPTY_DEFAULT_CATALOG);
    renderPlayer();
    openFindDialog();

    await waitFor(() => expect(languageSelect().value).toBe(''));
    expect(languageSelect().options[0].textContent).toBe(SUBTITLE_CHOOSE_LANGUAGE_COPY);
    expect(searchQueries).toEqual([]);
    expect(findDialog().querySelector('[data-group-status]')).toBeNull();
  });

  it('adds a language search without replacing preferred results and renders server order as-is', async () => {
    renderPlayer();
    openFindDialog();
    await readyPopup();

    fireEvent.change(languageSelect(), { target: { value: 'en' } });
    fireEvent.click(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    );

    await waitFor(() => expect(searchQueries).toEqual(['pt-BR', 'en']));
    await within(findDialog()).findByText(`${SEARCH.candidates[0].releaseName}-en`);
    const names = within(findDialog())
      .getAllByRole('checkbox')
      .map((box) => box.getAttribute('aria-label'));
    expect(names).toEqual([
      ...SEARCH.candidates.map((candidate) => subtitleSelectCandidateLabel(candidate.releaseName)),
      ...SEARCH.candidates.map((candidate) =>
        subtitleSelectCandidateLabel(`${candidate.releaseName}-en`),
      ),
    ]);
  });

  it('discards a superseded retry response from an earlier attempt', async () => {
    serveSearchProblem(504, { status: 504, reason: 'provider_timeout' });
    renderPlayer();
    openFindDialog();
    expect(await screen.findByText('The subtitle provider timed out.')).toBeInTheDocument();

    let attempts = 0;
    let releaseStale!: () => void;
    const staleGate = new Promise<void>((resolve) => {
      releaseStale = resolve;
    });
    server.use(
      http.get('*/api/movies/:id/subtitles/search', async () => {
        attempts += 1;
        if (attempts === 2) await staleGate;
        const release =
          attempts === 1
            ? 'Dune.2021.INITIAL-PARTIAL'
            : attempts === 2
              ? 'Dune.2021.EN-STALE'
              : 'Dune.2021.PT-FRESH';
        const frame = settledFrame(
          SEARCH,
          'pt-BR',
          undefined,
          SEARCH.candidates.map((candidate, index) => ({
            ...candidate,
            candidateId: `${candidate.candidateId}-${attempts}`,
            releaseName: index === 0 ? release : `${release}-${index}`,
          })),
        );
        return streamResponse(attempts === 1 ? [frame] : [frame, completedFrame()]);
      }),
    );

    fireEvent.click(retryGroup('pt-BR'));
    await screen.findByText('Dune.2021.INITIAL-PARTIAL');
    await screen.findByText(SUBTITLE_SEARCH_INCOMPLETE_COPY);
    fireEvent.click(retryGroup('pt-BR'));
    await act(async () => {
      await sleep(0);
    });
    fireEvent.click(retryGroup('pt-BR'));

    expect(await screen.findByText('Dune.2021.PT-FRESH')).toBeInTheDocument();
    await act(async () => {
      releaseStale();
      await sleep(220);
    });
    expect(screen.queryByText('Dune.2021.EN-STALE')).toBeNull();
  });

  it('keeps retained results visible while a deferred language search is pending', async () => {
    renderPlayer();
    openFindDialog();
    await readyPopup();

    server.use(
      http.get('*/api/movies/:id/subtitles/search', async ({ request }) => {
        if (new URL(request.url).searchParams.get('language') === 'en') {
          const scoped = languageScopedBody(SEARCH, 'en');
          const encoder = new TextEncoder();
          const body = new ReadableStream<Uint8Array>({
            async start(controller) {
              controller.enqueue(encoder.encode(settledFrame(scoped, 'en')));
              await sleep(180);
              controller.enqueue(encoder.encode(completedFrame()));
              controller.close();
            },
          });
          return new HttpResponse(body, { status: 200, headers: SSE_HEADERS });
        }
        return streamResponse([settledFrame(SEARCH, 'pt-BR'), completedFrame()]);
      }),
    );

    fireEvent.change(languageSelect(), { target: { value: 'en' } });
    fireEvent.click(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    );

    await within(findDialog()).findByText(`${SEARCH.candidates[0].releaseName}-en`);
    await waitFor(() => expect(groupFor('en').getAttribute('data-group-status')).toBe('searching'));
    // The settled language keeps its rows while the added group is still answering.
    expect(resultCheckbox(SEARCH.candidates[0].releaseName)).toBeEnabled();
    // FR-018: there is no per-row Get button to disable at all.
    expect(within(findDialog()).queryByRole('button', { name: /^Get subtitle / })).toBeNull();

    await readyPopup();
    expect(groupFor('en').getAttribute('data-group-status')).toBe('ready');
  });

  it('keeps Off and the installed tracks in the panel while the popup lists remote results', async () => {
    renderPlayer();
    await screen.findByRole('radio', { name: TRACKS[0].label });
    openFindDialog();
    await readyPopup();

    expect(within(region()).getByRole('radio', { name: 'Off' })).toBeInTheDocument();
    expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toBeInTheDocument();
    expect(within(findDialog()).queryByRole('radio')).toBeNull();
    expect(resultCheckbox(SEARCH.candidates[0].releaseName)).toBeInTheDocument();
  });

  it('renders the quota line with a local reset time and unavailable when unknown', async () => {
    renderPlayer();
    openFindDialog();
    await readyPopup();
    openDetails();

    expect(within(findDialog()).getByText(/Quota: 98 downloads left/)).toBeInTheDocument();

    const unknownQuota = {
      ...SEARCH,
      quota: { remainingDownloads: null, resetAtUtc: null },
      providers: [
        { ...SEARCH.providers[0], quota: { remainingDownloads: null, resetAtUtc: null } },
      ],
    };
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        return streamResponse([settledFrame(unknownQuota, language), completedFrame()]);
      }),
    );
    fireEvent.change(languageSelect(), { target: { value: 'en' } });
    fireEvent.click(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    );

    await waitFor(() =>
      expect(
        within(findDialog()).getAllByText(SUBTITLE_QUOTA_UNAVAILABLE_COPY).length,
      ).toBeGreaterThan(0),
    );
    expect(within(findDialog()).queryByText(/Quota: 0/)).toBeNull();
  });
});

describe('subtitle download states', () => {
  it('posts only the candidate id and activates the returned track for the current movie', async () => {
    renderPlayer();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);

    await waitFor(() => expect(downloadBodies).toEqual([{ candidateId: 'cand-96' }]));
    await waitFor(() => {
      expect(within(region()).getByRole('radio', { name: DOWNLOADED.track.label })).toHaveAttribute(
        'aria-checked',
        'true',
      );
    });
  });

  it('shows the row waiting while one download is in flight and never starts a second batch', async () => {
    serveDownload(DOWNLOADED, { delayMs: 120 });
    renderPlayer();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);

    expect(
      within(popupRow(SEARCH.candidates[0].releaseName)).getByText(SUBTITLE_BATCH_WAITING_COPY),
    ).toBeInTheDocument();
    for (const candidate of SEARCH.candidates) {
      expect(resultCheckbox(candidate.releaseName)).toBeDisabled();
    }
    expect(
      within(findDialog()).queryByRole('button', { name: /^(Download and play|Download \d+)$/ }),
    ).toBeNull();
    await waitFor(() => expect(downloadBodies).toHaveLength(1));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(downloadBodies).toHaveLength(1);
  });

  it('never fires POST when download availability is disabled and searches anyway', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        const readOnly = {
          ...SEARCH,
          downloadAvailability: { enabled: false, reason: 'read_only_library' },
        };
        return streamResponse([settledFrame(readOnly, language), completedFrame()]);
      }),
    );
    renderPlayer();
    openFindDialog();

    await within(findDialog()).findByText(SUBTITLE_READ_ONLY_COPY);
    expect(within(findDialog()).getByText(SEARCH.candidates[0].releaseName)).toBeInTheDocument();
    within(findDialog())
      .getAllByRole('checkbox')
      .forEach((box) => expect(box).toBeDisabled());

    fireEvent.click(within(findDialog()).getByText(SEARCH.candidates[0].releaseName));
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 30));
    });
    expect(downloadBodies).toEqual([]);
  });

  it('maps a download quota 429 to quota copy with a local reset and disables the row tick', async () => {
    serveDownloadProblem(429, {
      status: 429,
      reason: 'download_quota_exhausted',
      quota: { remainingDownloads: 0, resetAtUtc: '2026-03-04T14:32:00+00:00' },
    });
    renderPlayer();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);

    expect(await screen.findByText(/Download quota reached\. Resets at .+\./)).toBeInTheDocument();
    expect(screen.queryByText(SUBTITLE_SEARCH_RATE_LIMITED_COPY)).toBeNull();
    await waitFor(() => expect(resultCheckbox(SEARCH.candidates[0].releaseName)).toBeDisabled());
  });

  it('maps a search 429 to search rate-limit copy and never to download quota copy', async () => {
    serveSearchProblem(429, { status: 429, reason: 'search_rate_limited' });
    renderPlayer();
    openFindDialog();

    expect(
      await within(findDialog()).findByText(SUBTITLE_SEARCH_RATE_LIMITED_COPY),
    ).toBeInTheDocument();
    expect(within(findDialog()).queryByText(SUBTITLE_QUOTA_REACHED_COPY)).toBeNull();
    expect(within(findDialog()).queryByText(/Download quota reached/)).toBeNull();
    expect(within(region()).getByRole('radio', { name: 'Off' })).toBeInTheDocument();
  });

  it('shows a stale candidate 400 inline without retrying the paid call', async () => {
    serveDownloadProblem(400, { status: 400, reason: 'stale_candidate' });
    renderPlayer();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);

    expect(await screen.findByText(SUBTITLE_BATCH_EXPIRED_COPY)).toBeInTheDocument();
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 40));
    });
    expect(downloadBodies).toHaveLength(1);
    expect(resultCheckbox(SEARCH.candidates[0].releaseName)).toBeEnabled();
  });

  it('offers a manual Retry after a provider timeout without an automatic retry', async () => {
    serveSearchProblem(504, { status: 504, reason: 'provider_timeout' });
    renderPlayer();
    openFindDialog();

    expect(await screen.findByText('The subtitle provider timed out.')).toBeInTheDocument();
    const attemptsAfterFailure = searchQueries.length;
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 60));
    });
    expect(searchQueries.length).toBe(attemptsAfterFailure);

    serveSearch();
    fireEvent.click(retryGroup('pt-BR'));

    await waitFor(() => expect(searchQueries.length).toBe(attemptsAfterFailure + 1));
    await readyPopup();
    expect(within(findDialog()).getByText(SEARCH.candidates[0].releaseName)).toBeInTheDocument();
    expect(media.calls).not.toContain('pause');
  });

  it('keeps playback and the active local track through every acquisition failure', async () => {
    renderPlayer();
    await openResults();
    fireEvent.click(within(region()).getByRole('radio', { name: TRACKS[0].label }));
    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );

    serveDownloadProblem(502, { status: 502, reason: 'provider_unavailable' });
    downloadRow(SEARCH.candidates[0].releaseName);

    expect(await screen.findByText(new RegExp(SUBTITLE_PROVIDER_FAILURE_COPY))).toBeInTheDocument();
    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );
    expect(media.calls).not.toContain('pause');
  });

  it('shows no-results copy while keeping Off and local tracks usable', async () => {
    serveSearch({ ...SEARCH, candidates: [] });
    renderPlayer();
    await screen.findByRole('radio', { name: TRACKS[0].label });
    openFindDialog();

    expect(await within(findDialog()).findByText(SUBTITLE_NO_RESULTS_COPY)).toBeInTheDocument();
    expect(within(region()).getByRole('radio', { name: 'Off' })).toBeInTheDocument();
    expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toBeInTheDocument();
    expect(within(findDialog()).queryByRole('button', { name: /^Get subtitle / })).toBeNull();
  });

  it('adds a changed-language download to local tracks without replacing newer results', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        const body = {
          ...SEARCH,
          candidates: [
            {
              ...SEARCH.candidates[0],
              candidateId: `cand-${language}`,
              releaseName: `Dune.2021.${language}-${language}`,
            },
          ],
        };
        return streamResponse([settledFrame(body, language), completedFrame()]);
      }),
    );
    serveDownload(DOWNLOADED, { delayMs: 100 });
    server.use(
      http.get('*/api/movies/:id/subtitles', () =>
        HttpResponse.json([...TRACKS, DOWNLOADED.track], { status: 200 }),
      ),
    );
    renderPlayer();
    await openResults();
    await within(findDialog()).findByText('Dune.2021.pt-BR-pt-BR');

    downloadRow('Dune.2021.pt-BR-pt-BR');

    await waitFor(() => expect(downloadBodies).toHaveLength(1));
    await waitFor(() => {
      expect(
        within(region()).getByRole('radio', { name: DOWNLOADED.track.label }),
      ).toBeInTheDocument();
    });
    // FR-025: the successful one-row batch closed the popup; reopening still lists both
    // languages' newest results instead of the download consuming them.
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    openFindDialog();
    await readyPopup();
    fireEvent.change(languageSelect(), { target: { value: 'en' } });
    fireEvent.click(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    );
    await within(findDialog()).findByText('Dune.2021.en-en');
    expect(within(findDialog()).getByText('Dune.2021.pt-BR-pt-BR')).toBeInTheDocument();
  });

  it('marks the active local track only and never shows a candidate active indicator', async () => {
    renderPlayer();
    await openResults();

    fireEvent.click(within(region()).getByRole('radio', { name: TRACKS[0].label }));
    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );

    const checked = within(region())
      .getAllByRole('radio')
      .filter((radio) => radio.getAttribute('aria-checked') === 'true');
    expect(checked.map((radio) => radio.getAttribute('aria-label'))).toEqual([TRACKS[0].label]);

    for (const candidate of SEARCH.candidates) {
      const row = popupRow(candidate.releaseName);
      expect(row.querySelector('[aria-checked]')).toBeNull();
      expect(row.querySelector('[role="radio"]')).toBeNull();
      expect(row.textContent).not.toMatch(/active/i);
    }
  });
});

describe('subtitle download refresh selection', () => {
  it('keeps the downloaded track selected through a reload that reorders and relabels it', async () => {
    let listCalls = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles', () => {
        listCalls += 1;
        return HttpResponse.json(listCalls === 1 ? TRACKS : [RELOADED_DOWNLOADED, ...TRACKS], {
          status: 200,
        });
      }),
    );
    renderPlayer();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);

    await waitFor(() => expect(listCalls).toBeGreaterThanOrEqual(2));
    await waitFor(() => {
      const options = within(region()).getAllByRole('radio');
      expect(options.map((option) => option.getAttribute('data-track-id'))).toEqual([
        '',
        RELOADED_DOWNLOADED.id,
        TRACKS[0].id,
        TRACKS[1].id,
      ]);
      expect(options[1]).toHaveAttribute('aria-checked', 'true');
      expect(options[1]).toHaveAttribute('aria-label', RELOADED_DOWNLOADED.label);
    });
  });

  it('keeps a newer manual choice made during an in-flight refresh', async () => {
    let listCalls = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles', async () => {
        listCalls += 1;
        if (listCalls === 1) return HttpResponse.json(TRACKS, { status: 200 });
        await new Promise((resolve) => setTimeout(resolve, 180));
        return HttpResponse.json([DOWNLOADED.track, ...TRACKS], { status: 200 });
      }),
    );
    renderPlayer();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);
    await waitFor(() => expect(listCalls).toBe(2));
    fireEvent.click(within(region()).getByRole('radio', { name: TRACKS[0].label }));

    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 240));
    });
    expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toHaveAttribute(
      'aria-checked',
      'true',
    );
  });

  it('keeps explicit Off chosen during an in-flight refresh', async () => {
    let listCalls = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles', async () => {
        listCalls += 1;
        if (listCalls === 1) return HttpResponse.json(TRACKS, { status: 200 });
        await new Promise((resolve) => setTimeout(resolve, 180));
        return HttpResponse.json([DOWNLOADED.track, ...TRACKS], { status: 200 });
      }),
    );
    renderPlayer();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);
    await waitFor(() => expect(listCalls).toBe(2));
    fireEvent.click(within(region()).getByRole('radio', { name: 'Off' }));

    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: 'Off' })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 240));
    });
    expect(within(region()).getByRole('radio', { name: 'Off' })).toHaveAttribute(
      'aria-checked',
      'true',
    );
  });

  it('preserves the existing absent-track merge when the refreshed list omits the download', async () => {
    let listCalls = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles', () => {
        listCalls += 1;
        return HttpResponse.json(TRACKS, { status: 200 });
      }),
    );
    renderPlayer();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);
    await waitFor(() => expect(listCalls).toBeGreaterThanOrEqual(2));
    await waitFor(() => {
      const options = within(region()).getAllByRole('radio');
      expect(options.map((option) => option.getAttribute('data-track-id'))).toEqual([
        '',
        TRACKS[0].id,
        TRACKS[1].id,
        DOWNLOADED.track.id,
      ]);
      expect(options[3]).toHaveAttribute('aria-checked', 'true');
    });
  });

  it('carries refreshed server metadata into the downloaded selection by track id', async () => {
    let listCalls = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles', () => {
        listCalls += 1;
        return HttpResponse.json(listCalls === 1 ? TRACKS : [RELOADED_DOWNLOADED, ...TRACKS], {
          status: 200,
        });
      }),
    );
    const { result } = renderHook(() => useSubtitlePlayback(1));
    await waitFor(() => expect(result.current.listStatus).toBe('ready'));

    act(() => result.current.refreshAfterDownload(DOWNLOADED.track));

    await waitFor(() => expect(result.current.selection?.trackId).toBe(DOWNLOADED.track.id));
    await waitFor(() => expect(result.current.selection?.label).toBe(RELOADED_DOWNLOADED.label));
    expect(result.current.tracks[0]).toEqual(RELOADED_DOWNLOADED);
  });
});

describe('API failure reporting for raw subtitle calls', () => {
  let queue: ApiFailureToastQueue;
  let publish: ReturnType<typeof vi.spyOn>;

  function renderWithToasts(): ReturnType<typeof render> {
    const view = render(
      <>
        <ApiFailureToastHost queue={queue} />
        <BrowserPlayer title="Dune" movieId={1} streamUrl="/api/movies/1/stream" />
      </>,
    );
    const trigger = within(region()).getByRole('button', { name: SUBTITLES_LABEL });
    if (trigger.getAttribute('aria-expanded') !== 'true') fireEvent.click(trigger);
    return view;
  }

  function shownToasts(): HTMLElement[] {
    return Array.from(document.querySelectorAll<HTMLElement>('.lamu-toast'));
  }

  function expectOneToast(
    title: string,
    status: string,
    reason: string | undefined,
    traceId: string,
  ): void {
    expect(publish).toHaveBeenCalledTimes(1);
    expect(shownToasts()).toHaveLength(1);
    const toast = shownToasts()[0];
    expect(toast).toHaveTextContent(title);
    expect(toast).toHaveTextContent(`Status: ${status}`);
    if (reason) expect(toast).toHaveTextContent(reason);
    expect(toast).toHaveTextContent(`Trace ID: ${traceId}`);
  }

  function expectNetworkToast(): void {
    expectOneToast('Network error', 'Unavailable', undefined, 'Unavailable');
  }

  beforeEach(() => {
    queue = apiFailureToastQueue;
    queue.reset();
    publish = vi.spyOn(queue, 'publish');
  });

  afterEach(() => {
    queue.reset();
  });

  it('reports a catalog HTTP failure with response precedence and keeps the inline catalog error', async () => {
    server.use(
      http.get('*/api/subtitles/languages', () =>
        HttpResponse.json(
          {
            status: 503,
            title: 'Catalog unavailable',
            reason: 'catalog offline',
            traceId: 'trace-catalog',
            detail: 'hidden catalog path',
          },
          {
            status: 500,
            headers: { 'Content-Type': 'application/problem+json' },
          },
        ),
      ),
    );

    renderWithToasts();
    openFindDialog();

    await waitFor(() => expect(publish).toHaveBeenCalledTimes(1));
    expectOneToast('Catalog unavailable', '500', 'catalog offline', 'trace-catalog');
    expect(document.body.textContent).not.toContain('hidden catalog path');
    await waitFor(() => expect(languageSelect().value).toBe(''));
    expect(languageSelect()).toBeDisabled();
    expect(searchQueries).toEqual([]);
  });

  it('reports a catalog transport rejection as a network error', async () => {
    server.use(http.get('*/api/subtitles/languages', () => HttpResponse.error()));

    renderWithToasts();
    openFindDialog();

    await waitFor(() => expect(publish).toHaveBeenCalledTimes(1));
    expectNetworkToast();
    expect(document.body.textContent).not.toContain('Failed to fetch');
    await waitFor(() => expect(languageSelect().value).toBe(''));
  });

  it.each(['', '<html>Bad gateway</html>', '{truncated'])(
    'reports an unusable search body (%s) as an HTTP failure with inline search copy',
    async (body) => {
      server.use(
        http.get(
          '*/api/movies/:id/subtitles/search',
          () =>
            new HttpResponse(body, {
              status: 502,
              headers: { 'Content-Type': 'text/html' },
            }),
        ),
      );

      renderWithToasts();
      openFindDialog();

      await waitFor(() => expect(publish).toHaveBeenCalledTimes(1));
      expectOneToast('Request failed', '502', undefined, 'Unavailable');
      expect(
        await within(findDialog()).findByText(SUBTITLE_SEARCH_FAILURE_COPY),
      ).toBeInTheDocument();
      expect(document.body.textContent).not.toContain('Bad gateway');
    },
  );

  it('reports each repeated search 429 once per execution and keeps the inline quota copy', async () => {
    serveSearchProblem(429, {
      status: 429,
      title: 'Too many requests',
      reason: 'search_rate_limited',
      traceId: 'trace-429',
      detail: 'hidden search path',
    });

    renderWithToasts();
    openFindDialog();

    expect(
      await within(findDialog()).findByText(SUBTITLE_SEARCH_RATE_LIMITED_COPY),
    ).toBeInTheDocument();
    expectOneToast('Too many requests', '429', 'search_rate_limited', 'trace-429');
    expect(document.body.textContent).not.toContain('hidden search path');

    fireEvent.click(retryGroup('pt-BR'));

    await waitFor(() => expect(publish).toHaveBeenCalledTimes(2));
    expect(shownToasts()).toHaveLength(2);
    expect(
      await within(findDialog()).findByText(SUBTITLE_SEARCH_RATE_LIMITED_COPY),
    ).toBeInTheDocument();
  });

  it('reports each download 429 once per execution and keeps the inline quota state', async () => {
    serveDownloadProblem(429, {
      status: 429,
      title: 'Quota reached',
      reason: 'download_quota_exhausted',
      traceId: 'trace-quota',
      quota: { remainingDownloads: 0, resetAtUtc: '2026-03-04T14:32:00+00:00' },
    });

    renderWithToasts();
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);

    await waitFor(() => expect(publish).toHaveBeenCalledTimes(1));
    expectOneToast('Quota reached', '429', 'download_quota_exhausted', 'trace-quota');
    expect(await screen.findByText(/Download quota reached\. Resets at .+\./)).toBeInTheDocument();

    await waitFor(() => expect(resultCheckbox(SEARCH.candidates[0].releaseName)).toBeDisabled());

    // A newer search restores a fresh quota, so the next execution reports exactly once more.
    serveSearch();
    fireEvent.click(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    );
    await readyPopup();
    await waitFor(() => expect(resultCheckbox(SEARCH.candidates[0].releaseName)).toBeEnabled());
    downloadRow(SEARCH.candidates[0].releaseName);

    await waitFor(() => expect(publish).toHaveBeenCalledTimes(2));
    expect(shownToasts()).toHaveLength(2);
    expect(await screen.findByText(/Download quota reached\. Resets at .+\./)).toBeInTheDocument();
  });

  it('reports a download 5xx without optional fields and keeps the active local track', async () => {
    serveDownloadProblem(500, {
      status: 429,
      title: null,
      reason: 'provider_unavailable',
      traceId: null,
      detail: 'hidden download path',
    });

    renderWithToasts();
    fireEvent.click(await screen.findByRole('radio', { name: TRACKS[0].label }));
    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );

    await openResults();
    downloadRow(SEARCH.candidates[0].releaseName);

    await waitFor(() => expect(publish).toHaveBeenCalledTimes(1));
    expectOneToast('Request failed', '500', 'provider_unavailable', 'Unavailable');
    expect(await screen.findByText(new RegExp(SUBTITLE_PROVIDER_FAILURE_COPY))).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.getByRole('radio', { name: TRACKS[0].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );
    expect(document.body.textContent).not.toContain('hidden download path');
  });

  it('reports a rejected search fetch as a network error with inline search copy', async () => {
    server.use(http.get('*/api/movies/:id/subtitles/search', () => HttpResponse.error()));

    renderWithToasts();
    openFindDialog();

    await waitFor(() => expect(publish).toHaveBeenCalledTimes(1));
    expectNetworkToast();
    expect(await within(findDialog()).findByText(SUBTITLE_SEARCH_FAILURE_COPY)).toBeInTheDocument();
    expect(document.body.textContent).not.toContain('Failed to fetch');
  });

  it('reports a rejected download fetch as a network error with inline provider copy', async () => {
    server.use(http.post('*/api/movies/:id/subtitles/download', () => HttpResponse.error()));

    renderWithToasts();
    await openResults();
    downloadRow(SEARCH.candidates[0].releaseName);

    await waitFor(() => expect(publish).toHaveBeenCalledTimes(1));
    expectNetworkToast();
    expect(await screen.findByText(new RegExp(SUBTITLE_PROVIDER_FAILURE_COPY))).toBeInTheDocument();
    expect(document.body.textContent).not.toContain('Failed to fetch');
  });

  it('does not report a stale search failure superseded by a newer retry', async () => {
    let attempts = 0;
    let releaseStale!: () => void;
    const staleGate = new Promise<void>((resolve) => {
      releaseStale = resolve;
    });
    server.use(
      http.get('*/api/movies/:id/subtitles/search', async () => {
        attempts += 1;
        searchQueries.push('pt-BR');
        if (attempts === 1 || attempts === 2) {
          const release = attempts === 1 ? 'Dune.2021.INITIAL-PARTIAL' : 'Dune.2021.FRESH-2';
          return streamResponse([
            settledFrame(SEARCH, 'pt-BR', undefined, [
              {
                ...SEARCH.candidates[0],
                candidateId: `cand-${attempts}`,
                releaseName: release,
              },
            ]),
          ]);
        }
        if (attempts === 3) {
          await staleGate;
          return HttpResponse.json(
            { status: 503, title: 'Stale failure', traceId: 'trace-stale' },
            { status: 503, headers: { 'Content-Type': 'application/problem+json' } },
          );
        }
        return streamResponse([
          settledFrame(SEARCH, 'pt-BR', undefined, [
            {
              ...SEARCH.candidates[0],
              candidateId: 'cand-4',
              releaseName: 'Dune.2021.FRESH-4',
            },
          ]),
          completedFrame(),
        ]);
      }),
    );

    renderWithToasts();
    openFindDialog();
    expect(await screen.findByText('Dune.2021.INITIAL-PARTIAL')).toBeInTheDocument();

    fireEvent.click(retryGroup('pt-BR'));
    await screen.findByText('Dune.2021.FRESH-2');
    fireEvent.click(retryGroup('pt-BR'));
    await act(async () => {
      await sleep(0);
    });
    fireEvent.click(retryGroup('pt-BR'));

    expect(await screen.findByText('Dune.2021.FRESH-4')).toBeInTheDocument();
    await act(async () => {
      releaseStale();
      await sleep(220);
    });
    expect(publish).not.toHaveBeenCalled();
    expect(shownToasts()).toEqual([]);
    expect(document.body.textContent).not.toContain('Stale failure');
  });

  it('does not report an in-flight search failure after the player unmounts', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', async ({ request }) => {
        searchQueries.push(new URL(request.url).searchParams.get('language') ?? '');
        await new Promise((resolve) => setTimeout(resolve, 150));
        return HttpResponse.json(
          { status: 503, title: 'Unmounted failure', traceId: 'trace-unmounted' },
          { status: 503, headers: { 'Content-Type': 'application/problem+json' } },
        );
      }),
    );

    const view = renderWithToasts();
    openFindDialog();
    await waitFor(() => expect(searchQueries).toEqual(['pt-BR']));

    view.unmount();
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 250));
    });

    expect(publish).not.toHaveBeenCalled();
  });

  it('does not report an unrelated programming throw as a network error', async () => {
    vi.spyOn(client, 'POST').mockRejectedValueOnce(new Error('programming bug'));

    renderWithToasts();
    await openResults();
    downloadRow(SEARCH.candidates[0].releaseName);

    expect(await screen.findByText(new RegExp(SUBTITLE_PROVIDER_FAILURE_COPY))).toBeInTheDocument();
    expect(publish).not.toHaveBeenCalled();
    expect(shownToasts()).toEqual([]);
    expect(document.body.textContent).not.toContain('programming bug');
  });
});

describe('progressive grouped subtitle search', () => {
  const PROVIDER_A: SubtitleProviderOutcome = {
    providerId: 'Provider-A',
    state: 'ok',
    reason: 'ok',
    quota: { remainingDownloads: 9, resetAtUtc: null },
  };
  const PROVIDER_B: SubtitleProviderOutcome = {
    providerId: 'Provider-B',
    state: 'ok',
    reason: 'ok',
    quota: null,
  };

  function candidate(
    candidateId: string,
    language: string,
    releaseName: string,
    matchPercent: number,
    hashMatch = false,
    providerId = PROVIDER_A.providerId,
  ): SubtitleSearchResponse['candidates'][number] {
    return {
      ...SEARCH.candidates[0],
      candidateId,
      language,
      releaseName,
      matchPercent,
      hashMatch,
      providerId,
    };
  }

  it('fills two preferred language groups from two providers before the slower provider settles', async () => {
    serveCatalog({ ...CATALOG, preferredLanguageCodes: ['pt-BR', 'en'] });
    let releaseSecond!: () => void;
    const slowerProvider = new Promise<void>((resolve) => {
      releaseSecond = resolve;
    });
    server.use(
      http.get('*/api/movies/:id/subtitles/search', async ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        searchQueries.push(language);
        searchAcceptHeaders.push(request.headers.get('accept'));
        const first = settledFrame(SEARCH, language, PROVIDER_A, [
          candidate(`a-${language}`, language, `${language}-A`, 96),
        ]);
        const second = settledFrame(SEARCH, language, PROVIDER_B, [
          candidate(`b-${language}`, language, `${language}-B`, 99, false, PROVIDER_B.providerId),
        ]);
        const encoder = new TextEncoder();
        const body = new ReadableStream<Uint8Array>({
          async start(controller) {
            controller.enqueue(encoder.encode(first));
            await slowerProvider;
            controller.enqueue(encoder.encode(second));
            controller.enqueue(encoder.encode(completedFrame(2)));
            controller.close();
          },
        });
        return new HttpResponse(body, { status: 200, headers: SSE_HEADERS });
      }),
    );

    renderPlayer();
    openFindDialog();
    await waitFor(() => expect(searchQueries.slice().sort()).toEqual(['en', 'pt-BR']));
    expect(await screen.findByText('pt-BR-A')).toBeInTheDocument();
    expect(await screen.findByText('en-A')).toBeInTheDocument();
    expect(screen.queryByText('pt-BR-B')).toBeNull();
    expect(screen.queryByText('en-B')).toBeNull();
    expect(
      within(languageGroup('pt-BR')).getByText(subtitleGroupHeading(CATALOG.languages[0], 1)),
    ).toBeInTheDocument();
    expect(within(languageGroup('pt-BR')).getByText('1 provider answered')).toBeInTheDocument();
    expect(within(languageGroup('pt-BR')).getByText('Provider-A')).toBeInTheDocument();
    expect(searchAcceptHeaders).toHaveLength(2);
    searchAcceptHeaders.forEach((header) => expect(header).toContain('text/event-stream'));

    await act(async () => {
      releaseSecond();
      await sleep(0);
    });

    await screen.findByText('pt-BR-B');
    await screen.findByText('en-B');
    expect(
      within(languageGroup('pt-BR')).getByText(subtitleGroupHeading(CATALOG.languages[0], 2)),
    ).toBeInTheDocument();
    expect(
      within(languageGroup('en')).getByText(subtitleGroupHeading(CATALOG.languages[1], 2)),
    ).toBeInTheDocument();
    expect(
      within(languageGroup('pt-BR'))
        .getAllByRole('checkbox')
        .map((box) => box.getAttribute('aria-label')),
    ).toEqual([subtitleSelectCandidateLabel('pt-BR-B'), subtitleSelectCandidateLabel('pt-BR-A')]);
  });

  it('runs exactly one default-language search when preferences are empty', async () => {
    serveCatalog({
      ...CATALOG,
      defaultLanguage: 'pt-BR',
      preferredLanguageCodes: [],
    });
    renderPlayer();
    openFindDialog();

    await waitFor(() => expect(searchQueries).toEqual(['pt-BR']));
    expect(languageSelect().value).toBe('pt-BR');
    expect(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    ).toBeEnabled();
  });

  it('runs no automatic search when preferences are empty and default language is null', async () => {
    serveCatalog(EMPTY_DEFAULT_CATALOG);
    renderPlayer();
    openFindDialog();

    await waitFor(() => expect(languageSelect().value).toBe(''));
    expect(searchQueries).toEqual([]);
    expect(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    ).toBeDisabled();
  });

  it('places added languages after preferred groups in add order', async () => {
    const catalog = {
      ...CATALOG,
      preferredLanguageCodes: ['en'],
      languages: [
        ...CATALOG.languages,
        { code: 'fr', englishName: 'French', nativeName: 'Français' },
      ],
    };
    serveCatalog(catalog);
    renderPlayer();
    openFindDialog();
    await waitFor(() => expect(searchQueries).toEqual(['en']));

    fireEvent.change(languageSelect(), { target: { value: 'pt-BR' } });
    fireEvent.click(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    );
    await waitFor(() => expect(searchQueries).toContain('pt-BR'));
    fireEvent.change(languageSelect(), { target: { value: 'fr' } });
    fireEvent.click(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    );
    await waitFor(() => expect(searchQueries).toContain('fr'));
    await readyPopup();
    const headings = within(findDialog())
      .getAllByRole('heading')
      .filter((heading) => / \(\d+\)$/.test(heading.textContent ?? ''))
      .map((heading) => heading.textContent);
    expect(headings).toEqual([
      subtitleGroupHeading(catalog.languages[1], 3),
      subtitleGroupHeading(catalog.languages[0], 3),
      subtitleGroupHeading(catalog.languages[2], 3),
    ]);
  });

  it('keeps partial rows through an interrupted stream and retries only on demand', async () => {
    let attempts = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles/search', () => {
        attempts += 1;
        searchQueries.push('pt-BR');
        if (attempts > 1) {
          return streamResponse([
            settledFrame(SEARCH, 'pt-BR', PROVIDER_A, [
              candidate('partial', 'pt-BR', 'Dune.2021.PARTIAL-1', 90),
              candidate('fresh', 'pt-BR', 'Dune.2021.FRESH', 95),
            ]),
            completedFrame(),
          ]);
        }
        return streamResponse([
          settledFrame(SEARCH, 'pt-BR', PROVIDER_A, [
            candidate('partial', 'pt-BR', 'Dune.2021.PARTIAL-1', 90),
          ]),
        ]);
      }),
    );

    renderPlayer();
    openFindDialog();
    expect(await screen.findByText('Dune.2021.PARTIAL-1')).toBeInTheDocument();
    expect(await screen.findByText(SUBTITLE_SEARCH_INCOMPLETE_COPY)).toBeInTheDocument();
    await act(async () => {
      await sleep(40);
    });
    expect(searchQueries).toHaveLength(1);

    fireEvent.click(retryGroup('pt-BR'));
    expect(await screen.findByText('Dune.2021.FRESH')).toBeInTheDocument();
    expect(screen.getByText('Dune.2021.PARTIAL-1')).toBeInTheDocument();
    expect(screen.queryByText(SUBTITLE_SEARCH_INCOMPLETE_COPY)).toBeNull();
    expect(searchQueries).toHaveLength(2);
  });

  it('ignores stale search events when the media context changes', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', async ({ params }) => {
        const movieId = String(params.id);
        searchQueries.push(movieId);
        if (movieId === '1') await sleep(180);
        return streamResponse([
          settledFrame(SEARCH, 'pt-BR', PROVIDER_A, [
            candidate(`media-${movieId}`, 'pt-BR', `Dune.2021.MEDIA-${movieId}`, 90),
          ]),
          completedFrame(),
        ]);
      }),
    );

    const view = renderPlayer();
    openFindDialog();
    await waitFor(() => expect(searchQueries).toEqual(['1']));
    view.unmount();
    renderPlayer({ movieId: 2 });
    openFindDialog();
    await screen.findByText('Dune.2021.MEDIA-2');
    await act(async () => {
      await sleep(250);
    });
    expect(screen.queryByText('Dune.2021.MEDIA-1')).toBeNull();
  });

  it('requires the stream Accept header and treats a pre-stream 409 as an error session', async () => {
    serveSearchProblem(409, {
      status: 409,
      title: 'No usable providers',
      reason: 'provider_not_configured',
      traceId: 'trace-409',
    });
    renderPlayer();
    openFindDialog();

    expect(
      await within(findDialog()).findByText(SUBTITLE_PROVIDER_FAILURE_COPY),
    ).toBeInTheDocument();
    expect(searchAcceptHeaders).toHaveLength(1);
    expect(searchAcceptHeaders[0]).toContain('text/event-stream');
    expect(within(findDialog()).queryByRole('button', { name: /^Get subtitle / })).toBeNull();
  });

  it('parses split chunks, ignores unknown events and consumes both named payloads', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', () => {
        const settled = JSON.stringify({
          provider: PROVIDER_A,
          candidates: [candidate('chunked', 'pt-BR', 'Dune.2021.CHUNKED', 94)],
          downloadAvailability: SEARCH.downloadAvailability,
        } satisfies ProviderSettledEvent);
        return streamResponse([
          'event: unknown\ndata: {"ignored":true}\n\nevent: providerSet',
          `tled\ndata: ${settled}\n\nevent: searchCompleted\ndata: ${JSON.stringify({ settledProviderCount: 1 })}\n\n`,
        ]);
      }),
    );

    renderPlayer();
    openFindDialog();
    expect(await screen.findByText('Dune.2021.CHUNKED')).toBeInTheDocument();
    await readyPopup();
    expect(groupFor('pt-BR').getAttribute('data-group-status')).toBe('ready');
    expect(screen.queryByText(/ignored/)).toBeNull();
  });

  it('shows first-event read-only candidates with reason, disabled ticks and zero POSTs', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', () =>
        streamResponse([
          settledFrame(
            {
              ...SEARCH,
              downloadAvailability: { enabled: false, reason: 'library is read only' },
            },
            'pt-BR',
            PROVIDER_A,
            [candidate('hash', 'pt-BR', 'Dune.2021.HASH', 97, true)],
          ),
        ]),
      ),
    );

    renderPlayer();
    openFindDialog();
    const row = await within(findDialog()).findByText('Dune.2021.HASH');
    expect(row.closest('tr')).toHaveTextContent(PROVIDER_A.providerId);
    expect(row.closest('tr')).toHaveTextContent(EXACT_FILE_COPY);
    // FR-019: one read-only reason line above the table, results still shown.
    expect(
      await within(findDialog()).findByText(`${SUBTITLE_READ_ONLY_COPY} (library is read only)`),
    ).toBeInTheDocument();
    expect(
      within(findDialog()).getAllByText(`${SUBTITLE_READ_ONLY_COPY} (library is read only)`),
    ).toHaveLength(1);
    expect(
      await within(findDialog()).findByText(SUBTITLE_SEARCH_INCOMPLETE_COPY),
    ).toBeInTheDocument();
    within(findDialog())
      .getAllByRole('checkbox')
      .forEach((box) => expect(box).toBeDisabled());

    fireEvent.click(row);
    await act(async () => {
      await sleep(30);
    });
    expect(downloadBodies).toEqual([]);
  });
});

describe('provider summaries and quota from search', () => {
  const PROVIDER_A: SubtitleProviderOutcome = {
    providerId: 'Provider-A',
    state: 'ok',
    reason: 'ok',
    quota: { remainingDownloads: 9, resetAtUtc: null },
  };
  const PROVIDER_B: SubtitleProviderOutcome = {
    providerId: 'Provider-B',
    state: 'ok',
    reason: 'ok',
    quota: null,
  };

  function providerLine(list: HTMLElement, providerId: string): HTMLElement {
    const line = within(list).getByText(providerId).closest('.subtitles-tab-provider-summary');
    if (!(line instanceof HTMLElement)) throw new Error(`No provider line for ${providerId}`);
    return line;
  }

  it('names failed providers with safe reasons beside successful language outcomes', async () => {
    serveCatalog({ ...CATALOG, preferredLanguageCodes: ['pt-BR', 'en'] });
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        searchQueries.push(language);
        const primary: SubtitleProviderOutcome =
          language === 'en'
            ? PROVIDER_A
            : {
                providerId: PROVIDER_A.providerId,
                state: 'timeout',
                reason: 'provider_timeout',
                quota: null,
              };
        const secondary: SubtitleProviderOutcome =
          language === 'en'
            ? {
                providerId: PROVIDER_B.providerId,
                state: 'failed',
                reason: 'provider_unavailable',
                quota: null,
              }
            : PROVIDER_B;
        return streamResponse([
          settledFrame(SEARCH, language, primary),
          settledFrame(SEARCH, language, secondary),
          completedFrame(2),
        ]);
      }),
    );

    renderPlayer();
    openFindDialog();
    await waitFor(() => expect(searchQueries.slice().sort()).toEqual(['en', 'pt-BR']));
    await readyPopup();
    const dialog = within(findDialog());
    await waitFor(() =>
      expect(
        dialog.getByText(
          '2 providers answered · Provider-A not answering · Provider-B not answering',
        ),
      ).toBeInTheDocument(),
    );
    openDetails();
    const list = dialog.getByRole('list', { name: SUBTITLE_PROVIDER_SUMMARY_LABEL });
    expect(within(list).getByText('Provider-A')).toBeInTheDocument();
    expect(within(list).getByText('English: available')).toBeInTheDocument();
    expect(within(list).getByText('Portuguese (BR): timed out')).toBeInTheDocument();
    expect(within(list).getByText('Provider-B')).toBeInTheDocument();
    expect(within(list).getByText('English: unavailable')).toBeInTheDocument();
    expect(within(list).getByText('Portuguese (BR): available')).toBeInTheDocument();
  });

  it('shows known search quota per provider and keeps unknown explicit', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        return streamResponse([
          settledFrame(SEARCH, language, PROVIDER_A),
          settledFrame(SEARCH, language, PROVIDER_B),
          settledFrame(SEARCH, language, { ...PROVIDER_A, quota: null }),
          settledFrame(SEARCH, language, {
            ...PROVIDER_A,
            quota: { remainingDownloads: 7, resetAtUtc: null },
          }),
          completedFrame(2),
        ]);
      }),
    );

    renderPlayer();
    openFindDialog();
    await readyPopup();
    openDetails();
    const list = within(findDialog()).getByRole('list', {
      name: SUBTITLE_PROVIDER_SUMMARY_LABEL,
    });
    await waitFor(() =>
      expect(
        within(providerLine(list, 'Provider-A')).getByText(/Quota: 7 downloads left/),
      ).toBeInTheDocument(),
    );
    const unknownLine = providerLine(list, 'Provider-B');
    expect(within(unknownLine).getByText(SUBTITLE_QUOTA_UNAVAILABLE_COPY)).toBeInTheDocument();
    expect(
      within(providerLine(list, 'Provider-A')).queryByText(SUBTITLE_QUOTA_UNAVAILABLE_COPY),
    ).toBeNull();
  });

  it('follows the last observed search quota when two language searches overlap', async () => {
    serveCatalog({ ...CATALOG, preferredLanguageCodes: ['pt-BR', 'en'] });
    let releaseLater!: () => void;
    const laterSearch = new Promise<void>((resolve) => {
      releaseLater = resolve;
    });
    server.use(
      http.get('*/api/movies/:id/subtitles/search', async ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        searchQueries.push(language);
        const provider =
          language === 'en'
            ? PROVIDER_A
            : { ...PROVIDER_A, quota: { remainingDownloads: 3, resetAtUtc: null } };
        if (language === 'pt-BR') await laterSearch;
        return streamResponse([settledFrame(SEARCH, language, provider), completedFrame(2)]);
      }),
    );

    renderPlayer();
    openFindDialog();
    await waitFor(() => expect(searchQueries.slice().sort()).toEqual(['en', 'pt-BR']));
    await waitFor(() =>
      expect(within(findDialog()).getByText(/1 provider answered/)).toBeInTheDocument(),
    );
    openDetails();
    const list = within(findDialog()).getByRole('list', {
      name: SUBTITLE_PROVIDER_SUMMARY_LABEL,
    });
    await waitFor(() =>
      expect(
        within(providerLine(list, 'Provider-A')).getByText(/Quota: 9 downloads left/),
      ).toBeInTheDocument(),
    );

    await act(async () => {
      releaseLater();
      await sleep(0);
    });

    await waitFor(() =>
      expect(
        within(providerLine(list, 'Provider-A')).getByText(/Quota: 3 downloads left/),
      ).toBeInTheDocument(),
    );
  });
});

describe('subtitle batch download', () => {
  const BATCH_PROVIDER_A: SubtitleProviderOutcome = {
    providerId: 'Provider-A',
    state: 'ok',
    reason: 'ok',
    quota: { remainingDownloads: 9, resetAtUtc: null },
  };

  function batchCandidate(
    candidateId: string,
    releaseName: string,
    matchPercent: number,
    providerId = BATCH_PROVIDER_A.providerId,
    language = 'pt-BR',
  ): SubtitleSearchResponse['candidates'][number] {
    return {
      candidateId,
      language,
      releaseName,
      matchPercent,
      downloadCount: 300,
      providerId,
      hashMatch: false,
    };
  }

  function rowFor(releaseName: string): HTMLElement {
    return popupRow(releaseName);
  }

  function selectRows(releaseNames: readonly string[]): void {
    for (const releaseName of releaseNames) {
      fireEvent.click(resultCheckbox(releaseName));
    }
  }

  function submitBatch(count: number): void {
    fireEvent.click(within(findDialog()).getByRole('button', { name: downloadLabel(count) }));
  }

  function problem(status: number, reason: string) {
    return HttpResponse.json(
      { status, reason },
      { status, headers: { 'Content-Type': 'application/problem+json' } },
    );
  }

  function serveBatchDownload(
    reply: (candidateId: string, index: number) => Response | Promise<Response>,
  ): void {
    server.use(
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloadBodies.push(body);
        return reply(body.candidateId, downloadBodies.length - 1);
      }),
    );
  }

  function serveBatchSearch(candidates: readonly SubtitleSearchResponse['candidates'][number][]) {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? 'pt-BR';
        searchQueries.push(language);
        return streamResponse([
          settledFrame(SEARCH, language, BATCH_PROVIDER_A, [...candidates]),
          completedFrame(),
        ]);
      }),
    );
  }

  function providerLine(list: HTMLElement, providerId: string): HTMLElement {
    const line = within(list).getByText(providerId).closest('.subtitles-tab-provider-summary');
    if (!(line instanceof HTMLElement)) throw new Error(`No provider line for ${providerId}`);
    return line;
  }

  it('posts three checked ids once in visual order and reloads tracks once', async () => {
    serveBatchDownload((candidateId) =>
      HttpResponse.json(
        {
          ...DOWNLOADED,
          track: { ...DOWNLOADED.track, id: `track-${candidateId}`, label: `Track ${candidateId}` },
        },
        { status: 201 },
      ),
    );
    renderPlayer();
    await openResults();
    const before = trackListRequests.filter((id) => id === '1').length;

    selectRows(SEARCH.candidates.map((candidate) => candidate.releaseName));
    submitBatch(3);

    await waitFor(() =>
      expect(downloadBodies).toEqual(
        SEARCH.candidates.map((candidate) => ({ candidateId: candidate.candidateId })),
      ),
    );
    await waitFor(() =>
      expect(trackListRequests.filter((id) => id === '1')).toHaveLength(before + 1),
    );
    // FR-025: every row succeeded, so the popup closed instead of lingering on the batch.
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('collects checked ids hash-first and keeps the served order on a full tie', async () => {
    serveBatchSearch([
      {
        ...batchCandidate('broad-high', 'Batch-BROAD-HIGH', 95),
        downloadCount: 300,
      },
      { ...batchCandidate('hash-first', 'Batch-HASH-FIRST', 80), hashMatch: true },
      batchCandidate('tie-first', 'Batch-TIE', 60),
      batchCandidate('tie-second', 'Batch-TIE', 60),
    ]);
    serveBatchDownload(() => HttpResponse.json(DOWNLOADED, { status: 201 }));
    renderPlayer();
    await openResults();

    for (const box of within(findDialog()).getAllByRole('checkbox')) {
      fireEvent.click(box);
    }
    submitBatch(4);

    await waitFor(() => expect(downloadBodies).toHaveLength(4));
    expect(downloadBodies).toEqual([
      { candidateId: 'hash-first' },
      { candidateId: 'broad-high' },
      { candidateId: 'tie-first' },
      { candidateId: 'tie-second' },
    ]);
  });

  it('marks failed and expired rows but still downloads later rows and reloads once', async () => {
    serveBatchDownload((candidateId) => {
      if (candidateId === 'cand-96') return problem(502, 'provider_unavailable');
      if (candidateId === 'cand-82') return problem(400, 'stale_candidate');
      return HttpResponse.json(DOWNLOADED, { status: 201 });
    });
    renderPlayer();
    await openResults();
    const before = trackListRequests.filter((id) => id === '1').length;

    selectRows(SEARCH.candidates.map((candidate) => candidate.releaseName));
    submitBatch(3);

    await waitFor(() => expect(downloadBodies).toHaveLength(3));
    expect(
      within(rowFor('Dune.2021.1080p.BluRay.x264-GROUP')).getByText(
        new RegExp(`^${SUBTITLE_BATCH_FAILED_COPY}`),
      ),
    ).toBeInTheDocument();
    expect(rowFor('Dune.2021.1080p.BluRay.x264-GROUP')).toHaveTextContent(
      SUBTITLE_PROVIDER_FAILURE_COPY,
    );
    expect(
      within(rowFor('Dune.2021.WEB-DL.H264-OTHER')).getByText(SUBTITLE_BATCH_EXPIRED_COPY),
    ).toBeInTheDocument();
    expect(
      within(rowFor('Dune.2021.HDCAM-LOW')).getByText(SUBTITLE_BATCH_DONE_COPY),
    ).toBeInTheDocument();
    await waitFor(() =>
      expect(trackListRequests.filter((id) => id === '1')).toHaveLength(before + 1),
    );
  });

  it('recovers an expired row with an explicit re-search and a fresh candidate in a later batch', async () => {
    const original = [
      batchCandidate('expired', 'Batch-EXPIRED', 90),
      batchCandidate('later', 'Batch-LATER', 80),
    ];
    serveBatchSearch(original);
    serveBatchDownload(async (candidateId) => {
      if (candidateId === 'later') await sleep(100);
      if (candidateId === 'expired') return problem(400, 'stale_candidate');
      return HttpResponse.json(DOWNLOADED, { status: 201 });
    });
    renderPlayer();
    openFindDialog();
    await screen.findByText('Batch-EXPIRED');
    const before = trackListRequests.filter((id) => id === '1').length;

    selectRows(['Batch-EXPIRED', 'Batch-LATER']);
    submitBatch(2);
    expect(await screen.findByText(SUBTITLE_BATCH_EXPIRED_COPY)).toBeInTheDocument();

    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? 'pt-BR';
        searchQueries.push(language);
        const candidates =
          language === 'en'
            ? [batchCandidate('fresh', 'Batch-FRESH', 99, BATCH_PROVIDER_A.providerId, 'en')]
            : original;
        return streamResponse([
          settledFrame(SEARCH, language, BATCH_PROVIDER_A, candidates),
          completedFrame(),
        ]);
      }),
    );
    fireEvent.change(languageSelect(), { target: { value: 'en' } });
    fireEvent.click(screen.getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }));
    await screen.findByText('Batch-FRESH');
    selectRows(['Batch-FRESH']);

    await waitFor(() =>
      expect(downloadBodies).toEqual([{ candidateId: 'expired' }, { candidateId: 'later' }]),
    );
    await waitFor(() =>
      expect(trackListRequests.filter((id) => id === '1')).toHaveLength(before + 1),
    );

    submitBatch(1);
    await waitFor(() =>
      expect(downloadBodies).toEqual([
        { candidateId: 'expired' },
        { candidateId: 'later' },
        { candidateId: 'fresh' },
      ]),
    );
    expect(downloadBodies.filter((body) => JSON.stringify(body).includes('expired'))).toHaveLength(
      1,
    );
    await waitFor(() =>
      expect(trackListRequests.filter((id) => id === '1')).toHaveLength(before + 2),
    );
  });

  it('reloads tracks once when every download in a batch fails', async () => {
    serveBatchDownload(() => problem(502, 'provider_unavailable'));
    renderPlayer();
    await openResults();
    const before = trackListRequests.filter((id) => id === '1').length;

    selectRows([SEARCH.candidates[0].releaseName, SEARCH.candidates[1].releaseName]);
    submitBatch(2);

    await waitFor(() => expect(downloadBodies).toHaveLength(2));
    expect(
      within(rowFor(SEARCH.candidates[0].releaseName)).getByText(
        new RegExp(`^${SUBTITLE_BATCH_FAILED_COPY}`),
      ),
    ).toBeInTheDocument();
    expect(
      within(rowFor(SEARCH.candidates[1].releaseName)).getByText(
        new RegExp(`^${SUBTITLE_BATCH_FAILED_COPY}`),
      ),
    ).toBeInTheDocument();
    await waitFor(() =>
      expect(trackListRequests.filter((id) => id === '1')).toHaveLength(before + 1),
    );
  });

  it('ignores a superseded batch and performs zero track refreshes for the old media', async () => {
    serveBatchDownload(async () => {
      await sleep(150);
      return HttpResponse.json(DOWNLOADED, { status: 201 });
    });
    const view = renderPlayer();
    await openResults();
    selectRows([SEARCH.candidates[0].releaseName]);
    submitBatch(1);
    await waitFor(() => expect(downloadBodies).toHaveLength(1));

    view.rerender(<BrowserPlayer title="Dune" movieId={2} streamUrl="/api/movies/2/stream" />);
    await waitFor(() => expect(trackListRequests).toContain('2'));
    await act(async () => {
      await sleep(220);
    });

    expect(trackListRequests.filter((id) => id === '2')).toHaveLength(1);
    expect(downloadBodies).toHaveLength(1);
  });

  it('keeps one active batch and preserves the submitted ids when results reorder', async () => {
    const reordered = [
      batchCandidate('batch-b', 'Batch-B', 96),
      batchCandidate('batch-a', 'Batch-A', 80),
    ];
    serveBatchSearch(reordered);
    serveBatchDownload(async () => {
      await sleep(120);
      return HttpResponse.json(DOWNLOADED, { status: 201 });
    });
    renderPlayer();
    openFindDialog();
    await screen.findByText('Batch-B');

    selectRows(['Batch-B', 'Batch-A']);
    serveBatchSearch([batchCandidate('batch-c', 'Batch-C', 99), ...reordered]);
    fireEvent.click(screen.getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }));
    await waitFor(() =>
      expect(
        within(languageGroup('pt-BR'))
          .getAllByRole('checkbox')
          .map((box) => box.getAttribute('aria-label')),
      ).toEqual([
        subtitleSelectCandidateLabel('Batch-C'),
        subtitleSelectCandidateLabel('Batch-B'),
        subtitleSelectCandidateLabel('Batch-A'),
      ]),
    );
    expect(
      within(languageGroup('pt-BR')).getByRole('checkbox', {
        name: subtitleSelectCandidateLabel('Batch-A'),
      }),
    ).toBeChecked();
    expect(
      within(languageGroup('pt-BR')).getByRole('checkbox', {
        name: subtitleSelectCandidateLabel('Batch-B'),
      }),
    ).toBeChecked();

    submitBatch(2);
    expect(within(rowFor('Batch-B')).getByText(SUBTITLE_BATCH_WAITING_COPY)).toBeInTheDocument();
    // FR-023: the claim is taken before any download work, so there is no second submit control.
    expect(
      within(findDialog()).queryByRole('button', { name: /^(Download and play|Download \d+)$/ }),
    ).toBeNull();

    serveBatchSearch([batchCandidate('batch-d', 'Batch-D', 100), ...reordered]);
    fireEvent.click(screen.getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }));
    await screen.findByText('Batch-D');

    await waitFor(() => expect(downloadBodies).toHaveLength(2));
    expect(downloadBodies).toEqual([{ candidateId: 'batch-b' }, { candidateId: 'batch-a' }]);
  });

  it('shows selected spend per provider and submits even above the observed quota', async () => {
    const metered: SubtitleProviderOutcome = {
      ...BATCH_PROVIDER_A,
      quota: { remainingDownloads: 1, resetAtUtc: null },
    };
    const second: SubtitleProviderOutcome = {
      providerId: 'Provider-B',
      state: 'ok',
      reason: 'ok',
      quota: { remainingDownloads: 3, resetAtUtc: null },
    };
    server.use(
      http.get('*/api/movies/:id/subtitles/search', () =>
        streamResponse([
          settledFrame(SEARCH, 'pt-BR', metered, [
            batchCandidate('spend-a1', 'Spend-A1', 96),
            batchCandidate('spend-a2', 'Spend-A2', 90),
          ]),
          settledFrame(SEARCH, 'pt-BR', second, [
            batchCandidate('spend-b1', 'Spend-B1', 80, second.providerId),
          ]),
          completedFrame(2),
        ]),
      ),
    );
    serveBatchDownload((candidateId) =>
      HttpResponse.json(
        {
          ...DOWNLOADED,
          track: { ...DOWNLOADED.track, id: `track-${candidateId}`, label: `Track ${candidateId}` },
        },
        { status: 201 },
      ),
    );
    renderPlayer();
    openFindDialog();
    await screen.findByText('Spend-A1');

    selectRows(['Spend-A1', 'Spend-A2', 'Spend-B1']);
    expect(
      within(findDialog()).getByText(subtitleSelectedSpendCopy('Provider-A', 2, 1)),
    ).toBeInTheDocument();
    expect(
      within(findDialog()).getByText(subtitleSelectedSpendCopy('Provider-B', 1, 3)),
    ).toBeInTheDocument();
    expect(within(findDialog()).getByRole('button', { name: downloadLabel(3) })).toBeEnabled();

    submitBatch(3);
    await waitFor(() => expect(downloadBodies).toHaveLength(3));
  });

  it('keeps a download quota observation ahead of an older search but lets a newer search update it', async () => {
    serveCatalog({ ...CATALOG, preferredLanguageCodes: ['pt-BR', 'en'] });
    let releaseStale!: () => void;
    const staleSearch = new Promise<void>((resolve) => {
      releaseStale = resolve;
    });
    let portugueseAttempts = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles/search', async ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        searchQueries.push(language);
        if (language === 'en') {
          return streamResponse([
            settledFrame(
              SEARCH,
              'en',
              { ...BATCH_PROVIDER_A, quota: { remainingDownloads: 9, resetAtUtc: null } },
              [batchCandidate('en-cand', 'EN-Row', 80, BATCH_PROVIDER_A.providerId, 'en')],
            ),
            completedFrame(),
          ]);
        }
        portugueseAttempts += 1;
        if (portugueseAttempts === 1) await staleSearch;
        return streamResponse([
          settledFrame(
            SEARCH,
            'pt-BR',
            {
              ...BATCH_PROVIDER_A,
              quota: { remainingDownloads: portugueseAttempts === 1 ? 1 : 7, resetAtUtc: null },
            },
            [batchCandidate(`pt-${portugueseAttempts}`, `PT-Row-${portugueseAttempts}`, 90)],
          ),
          completedFrame(),
        ]);
      }),
    );
    serveBatchDownload(() =>
      HttpResponse.json(
        {
          status: 429,
          reason: 'download_quota_exhausted',
          quota: { remainingDownloads: 5, resetAtUtc: null },
        },
        { status: 429, headers: { 'Content-Type': 'application/problem+json' } },
      ),
    );
    renderPlayer();
    openFindDialog();
    await screen.findByText('EN-Row');
    openDetails();
    const list = await within(findDialog()).findByRole('list', {
      name: SUBTITLE_PROVIDER_SUMMARY_LABEL,
    });
    await waitFor(() =>
      expect(
        within(providerLine(list, 'Provider-A')).getByText(/Quota: 9 downloads left/),
      ).toBeInTheDocument(),
    );

    downloadRow('EN-Row');
    await waitFor(() =>
      expect(
        within(providerLine(list, 'Provider-A')).getByText(/Quota: 5 downloads left/),
      ).toBeInTheDocument(),
    );

    await act(async () => {
      releaseStale();
      await sleep(30);
    });
    expect(
      within(providerLine(list, 'Provider-A')).queryByText(/Quota: 1 downloads left/),
    ).toBeNull();
    expect(
      within(providerLine(list, 'Provider-A')).getByText(/Quota: 5 downloads left/),
    ).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }));
    await waitFor(() =>
      expect(
        within(providerLine(list, 'Provider-A')).getByText(/Quota: 7 downloads left/),
      ).toBeInTheDocument(),
    );
  });

  it('disables batch download and issues zero posts under read-only availability', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? 'pt-BR';
        return streamResponse([
          settledFrame(
            { ...SEARCH, downloadAvailability: { enabled: false, reason: 'read_only_library' } },
            language,
            BATCH_PROVIDER_A,
            SEARCH.candidates,
          ),
          completedFrame(),
        ]);
      }),
    );
    renderPlayer();
    openFindDialog();
    await screen.findByText(SUBTITLE_READ_ONLY_COPY);

    selectRows([SEARCH.candidates[0].releaseName]);
    expect(resultCheckbox(SEARCH.candidates[0].releaseName)).toBeDisabled();
    const batch = within(findDialog()).getByRole('button', {
      name: downloadLabel(1),
    });
    expect(batch).toBeDisabled();
    fireEvent.click(batch);
    await act(async () => {
      await sleep(30);
    });
    expect(downloadBodies).toEqual([]);
  });
});

describe('subtitle selection accessibility', () => {
  it('labels every candidate checkbox with its release name', async () => {
    renderPlayer();
    openFindDialog();
    await readyPopup();
    fireEvent.change(languageSelect(), { target: { value: 'en' } });
    fireEvent.click(
      within(findDialog()).getByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL }),
    );
    await within(findDialog()).findByText(`${SEARCH.candidates[0].releaseName}-en`);

    await readyPopup();
    expect(within(findDialog()).getAllByRole('checkbox')).toHaveLength(
      SEARCH.candidates.length * 2,
    );
    for (const candidate of SEARCH.candidates) {
      for (const releaseName of [candidate.releaseName, `${candidate.releaseName}-en`]) {
        const checkbox = resultCheckbox(releaseName);
        expect(checkbox).toBeEnabled();
        expect(checkbox).not.toBeChecked();
      }
    }
  });

  it('announces the selection count on the batch control as rows are checked', async () => {
    renderPlayer();
    await openResults();

    for (const candidate of SEARCH.candidates.slice(0, 2)) {
      fireEvent.click(resultCheckbox(candidate.releaseName));
    }

    const announcement = findDialog().querySelector('.find-download-count');
    expect(announcement).toHaveTextContent(subtitleSelectedCountCopy(2));
    expect(announcement).toHaveAttribute('aria-live', 'polite');
    expect(announcement).toHaveAttribute('aria-atomic', 'true');
    expect(within(findDialog()).getByRole('button', { name: downloadLabel(2) })).toBeEnabled();

    fireEvent.click(resultCheckbox(SEARCH.candidates[1].releaseName));
    expect(announcement).toHaveTextContent(subtitleSelectedCountCopy(1));
  });
});

describe('must keep working (DEV-593 phase 2 regression pin)', () => {
  // Already pinned by existing cases in this suite, kept green and intentionally not duplicated:
  // - groups by language across providers -> 'fills two preferred language groups from two providers before the slower provider settles'
  // - one download after another through the existing route -> 'posts three checked ids once in visual order and reloads tracks once'
  // - a failed row never stops the later rows -> 'marks failed and expired rows but still downloads later rows and reloads once'
  // - the expired-candidate row -> 'recovers an expired row with an explicit re-search and a fresh candidate in a later batch'
  // - the quota count where known -> 'shows known search quota per provider and keeps unknown explicit'
  // - the failed provider named -> 'names failed providers with safe reasons beside successful language outcomes'

  it('publishes all three downloaded tracks after one serial batch', async () => {
    const published: SubtitleTrackDto[] = SEARCH.candidates.map((candidate) => ({
      id: `published-${candidate.candidateId}`,
      label: `Published ${candidate.releaseName}`,
      language: candidate.language,
      isDefault: false,
      provider: null,
      releaseName: null,
    }));
    let listCalls = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles', () => {
        listCalls += 1;
        return HttpResponse.json(listCalls === 1 ? TRACKS : [...published, ...TRACKS], {
          status: 200,
        });
      }),
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloadBodies.push(body);
        const track = published.find((entry) => entry.id === `published-${body.candidateId}`);
        if (!track) throw new Error(`no published track for ${body.candidateId}`);
        return HttpResponse.json({ ...DOWNLOADED, track }, { status: 201 });
      }),
    );

    renderPlayer();
    await openResults();

    for (const candidate of SEARCH.candidates) {
      fireEvent.click(resultCheckbox(candidate.releaseName));
    }
    fireEvent.click(within(findDialog()).getByRole('button', { name: downloadLabel(3) }));

    await waitFor(() => expect(downloadBodies).toHaveLength(3));
    await waitFor(() => {
      for (const track of published) {
        expect(within(region()).getByRole('radio', { name: track.label })).toBeInTheDocument();
      }
    });
    const checked = within(region())
      .getAllByRole('radio')
      .filter((radio) => radio.getAttribute('aria-checked') === 'true');
    expect(checked.map((radio) => radio.getAttribute('aria-label'))).toEqual([published[0].label]);
    expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toBeInTheDocument();
    expect(listCalls).toBe(2);
    expect(media.calls).not.toContain('pause');
  });

  it('switches between installed tracks while the video keeps playing', async () => {
    renderPlayer();
    // DEV-593 US1: the installed list is the settle gate; acquisition no longer loads here.
    await screen.findByRole('radio', { name: TRACKS[0].label });

    fireEvent.click(within(region()).getByRole('radio', { name: TRACKS[0].label }));
    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );

    media.calls.length = 0;
    fireEvent.click(within(region()).getByRole('radio', { name: TRACKS[1].label }));

    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: TRACKS[1].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );
    const checked = within(region())
      .getAllByRole('radio')
      .filter((radio) => radio.getAttribute('aria-checked') === 'true');
    expect(checked.map((radio) => radio.getAttribute('aria-label'))).toEqual([TRACKS[1].label]);
    expect(media.calls).not.toContain('pause');
  });

  it('keeps the video playing when a download hits the quota', async () => {
    serveDownloadProblem(429, {
      status: 429,
      reason: 'download_quota_exhausted',
      quota: { remainingDownloads: 0, resetAtUtc: '2026-03-04T14:32:00+00:00' },
    });
    let listCalls = 0;
    let releaseListReload!: () => void;
    const listReloadGate = new Promise<void>((resolve) => {
      releaseListReload = resolve;
    });
    server.use(
      http.get('*/api/movies/:id/subtitles', async () => {
        listCalls += 1;
        if (listCalls > 1) await listReloadGate;
        return HttpResponse.json(TRACKS, { status: 200 });
      }),
    );
    renderPlayer();
    await screen.findByRole('radio', { name: TRACKS[0].label });
    await openResults();

    downloadRow(SEARCH.candidates[0].releaseName);

    expect(await screen.findByText(/Download quota reached\. Resets at .+\./)).toBeInTheDocument();
    try {
      await waitFor(() => expect(listCalls).toBe(2));
      await waitFor(() =>
        expect(within(region()).queryByRole('radio', { name: TRACKS[0].label })).toBeNull(),
      );
    } finally {
      releaseListReload();
    }
    expect(
      await within(region()).findByRole('radio', { name: TRACKS[0].label }),
    ).toBeInTheDocument();
    expect(media.calls).not.toContain('pause');
  });

  it('keeps the video playing when the provider times out', async () => {
    serveSearchProblem(504, { status: 504, reason: 'provider_timeout' });
    renderPlayer();
    await screen.findByRole('radio', { name: TRACKS[0].label });
    openFindDialog();

    expect(
      await within(findDialog()).findByText('The subtitle provider timed out.'),
    ).toBeInTheDocument();
    expect(within(region()).getByRole('radio', { name: TRACKS[0].label })).toBeInTheDocument();
    expect(media.calls).not.toContain('pause');
  });

  it('keeps the video playing under the read-only library message', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        const readOnly = {
          ...SEARCH,
          downloadAvailability: { enabled: false, reason: 'read_only_library' },
        };
        return streamResponse([settledFrame(readOnly, language), completedFrame()]);
      }),
    );
    renderPlayer();
    openFindDialog();

    expect(await within(findDialog()).findByText(SUBTITLE_READ_ONLY_COPY)).toBeInTheDocument();
    within(findDialog())
      .getAllByRole('checkbox')
      .forEach((box) => expect(box).toBeDisabled());
    expect(media.calls).not.toContain('pause');
  });
});

describe('DEV-593 US1 installed-only side panel (tab content)', () => {
  const GROUPED_TRACKS: SubtitleTrackDto[] = [
    {
      id: 'tok-pt-1',
      label: 'Duna (2021)-pt-BR',
      language: 'pt-BR',
      isDefault: true,
      provider: 'BSPlayer',
      releaseName: 'Dune.2021.1080p.BluRay.x264-GROUP',
    },
    {
      id: 'tok-pt-2',
      label: 'Duna (2021)-pt-BR(1)',
      language: 'pt-BR',
      isDefault: false,
      provider: 'OpenSubtitles',
      releaseName: 'Dune.2021.WEB-DL.H264-OTHER',
    },
    {
      id: 'tok-en-1',
      label: 'Dune (2021)-en',
      language: 'en',
      isDefault: false,
      provider: 'BSPlayer',
      releaseName: 'Dune.2021.2160p.UHD.BluRay.x265-TERMINAL',
    },
  ];

  function tracks(): SubtitleTrackDto[] {
    return GROUPED_TRACKS;
  }

  async function openPanel(): Promise<HTMLElement> {
    return screen.findByRole('region', { name: subtitlePanelLabel('Dune') });
  }

  function installedGroup(surface: HTMLElement): HTMLElement {
    return within(surface).getByRole('radiogroup', { name: subtitleSelectLabel('Dune') });
  }

  function findMore(surface: HTMLElement): HTMLElement {
    return within(surface).getByRole('button', { name: SUBTITLE_FIND_MORE_COPY });
  }

  it('keeps both tabs and the close button with the Options tab unchanged', async () => {
    renderPlayer();
    const surface = await openPanel();

    expect(
      within(surface)
        .getAllByRole('tab')
        .map((tab) => tab.textContent),
    ).toEqual([SUBTITLES_LABEL, SUBTITLES_OPTIONS_LABEL]);
    expect(
      within(surface).getByRole('button', { name: CLOSE_SUBTITLES_PANEL_LABEL }),
    ).toBeInTheDocument();

    fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL }));
    expect(within(surface).getByText(SUBTITLE_DELAY_LABEL)).toBeInTheDocument();
  });

  it('lists Off then the installed tracks in DEV-553 grouping and order', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json(tracks(), { status: 200 })),
    );
    renderPlayer();
    const surface = await openPanel();
    const group = await waitFor(() => installedGroup(surface));

    expect(
      within(group)
        .getAllByRole('radio')
        .map((radio) => radio.getAttribute('aria-label')),
    ).toEqual([
      SUBTITLES_OFF_COPY,
      'Dune.2021.1080p.BluRay.x264-GROUP · BSPlayer',
      'Dune.2021.WEB-DL.H264-OTHER · OpenSubtitles',
      'Dune.2021.2160p.UHD.BluRay.x265-TERMINAL · BSPlayer',
    ]);
    expect(within(group).getByRole('radio', { name: SUBTITLES_OFF_COPY })).toHaveAttribute(
      'aria-checked',
      'true',
    );
    expect(
      within(surface)
        .getAllByRole('heading')
        .map((heading) => heading.textContent),
    ).toEqual(['Portuguese (BR)', 'English']);
  });

  it('keeps the selected track checked when the tab is left and reopened', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json(tracks(), { status: 200 })),
    );
    renderPlayer();
    const surface = await openPanel();
    const group = await waitFor(() => installedGroup(surface));
    const label = 'Dune.2021.WEB-DL.H264-OTHER · OpenSubtitles';

    fireEvent.click(within(group).getByRole('radio', { name: label }));
    fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_OPTIONS_LABEL }));
    fireEvent.click(within(surface).getByRole('tab', { name: SUBTITLES_LABEL }));

    const reopened = await waitFor(() => installedGroup(surface));
    expect(reopened.querySelector('[aria-checked="true"]')?.getAttribute('aria-label')).toBe(label);
    expect(within(reopened).getByRole('radio', { name: SUBTITLES_OFF_COPY })).toHaveAttribute(
      'aria-checked',
      'false',
    );
  });

  it('uses the full language name the dialog uses on every heading', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json(tracks(), { status: 200 })),
    );
    renderPlayer();
    const surface = await openPanel();

    const headings = await waitFor(() =>
      within(surface)
        .getAllByRole('heading')
        .map((heading) => heading.textContent),
    );
    expect(headings).toEqual(['Portuguese (BR)', 'English']);
    expect(headings).not.toContain('pt-BR');
  });

  it('renders the full wrapping release name and provider label', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json(tracks(), { status: 200 })),
    );
    renderPlayer();
    const surface = await openPanel();
    const group = await waitFor(() => installedGroup(surface));

    for (const track of GROUPED_TRACKS) {
      const option = within(group).getByRole('radio', {
        name: `${track.releaseName} · ${track.provider}`,
      });
      const label = option.querySelector('.subtitle-selector-option-label');
      expect(label).not.toBeNull();
      expect(label?.textContent).toBe(`${track.releaseName} · ${track.provider}`);
      expect(option).not.toHaveAttribute('title');
      expect(label?.textContent).not.toContain('…');
    }
  });

  it('offers Find more subtitles below the installed list', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json(tracks(), { status: 200 })),
    );
    renderPlayer();
    const surface = await openPanel();
    const group = await waitFor(() => installedGroup(surface));
    const button = findMore(surface);

    expect(group.compareDocumentPosition(button) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(button).toHaveTextContent('Find more subtitles');
  });

  it('says the movie has no subtitles yet and still offers Find more with no tracks', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json([], { status: 200 })),
    );
    renderPlayer();
    const surface = await openPanel();

    expect(await within(surface).findByText(SUBTITLE_NO_TRACKS_COPY)).toBeInTheDocument();
    expect(SUBTITLE_NO_TRACKS_COPY).toMatch(/has no subtitles yet/i);
    expect(within(surface).queryByRole('radiogroup')).toBeNull();
    expect(findMore(surface)).toBeInTheDocument();
  });

  it('shows no acquisition controls, provider summaries, quota or search results', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json(tracks(), { status: 200 })),
    );
    renderPlayer();
    const surface = await openPanel();
    await waitFor(() => installedGroup(surface));

    expect(within(surface).queryByRole('combobox')).toBeNull();
    expect(within(surface).queryByLabelText(SUBTITLE_LANGUAGE_LABEL)).toBeNull();
    expect(within(surface).queryByRole('button', { name: SUBTITLE_ADD_LANGUAGE_LABEL })).toBeNull();
    expect(
      within(surface).queryByRole('list', { name: SUBTITLE_PROVIDER_SUMMARY_LABEL }),
    ).toBeNull();
    expect(within(surface).queryAllByRole('button', { name: /^Get subtitle / })).toHaveLength(0);
    expect(within(surface).queryByRole('button', { name: /^Download selected/ })).toBeNull();
    expect(surface.textContent ?? '').not.toMatch(/Quota:/);
    expect(surface.textContent ?? '').not.toMatch(/\bselected\b/);
    expect(surface.textContent ?? '').not.toMatch(/Searching|No subtitles found/);
  });

  it('starts no subtitle search when the CC panel opens', async () => {
    let searches = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles/search', () => {
        searches += 1;
        return HttpResponse.json(SEARCH, { status: 200 });
      }),
    );
    renderPlayer();
    const surface = await openPanel();
    await waitFor(() => installedGroup(surface));

    expect(searches).toBe(0);
  });
});

describe('DEV-593 US2 find subtitles popup from the tab (Group A)', () => {
  const DIALOG_TITLE = `${FIND_SUBTITLES_COPY} · Dune (2021)`;

  function frame(): HTMLElement {
    const element = region().querySelector('.browser-player-frame');
    if (!element) throw new Error('expected the player frame');
    return element as HTMLElement;
  }

  function findMore(): HTMLButtonElement {
    return screen.getByRole('button', { name: SUBTITLE_FIND_MORE_COPY }) as HTMLButtonElement;
  }

  it('opens the in-player popup from Find more subtitles and leaves the CC panel open', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json([], { status: 200 })),
    );
    renderPlayer({ year: 2021 });
    await screen.findByText(SUBTITLE_NO_TRACKS_COPY);

    fireEvent.click(findMore());

    const dialog = await screen.findByRole('dialog', { name: DIALOG_TITLE });
    expect(frame().contains(dialog)).toBe(true);
    expect(screen.getByRole('tablist')).toBeInTheDocument();
    expect(
      within(region()).getByRole('region', { name: subtitlePanelLabel('Dune') }),
    ).toBeVisible();
  });

  it('closes with Escape, returns focus to Find more subtitles and starts no search', async () => {
    server.use(
      http.get('*/api/movies/:id/subtitles', () => HttpResponse.json([], { status: 200 })),
    );
    renderPlayer({ year: 2021 });
    await screen.findByText(SUBTITLE_NO_TRACKS_COPY);
    fireEvent.click(findMore());
    const dialog = await screen.findByRole('dialog', { name: DIALOG_TITLE });

    // DEV-593 US3 FR-014: opening the popup now starts the one dialog-scoped search.
    await waitFor(() => expect(searchQueries).toEqual(['pt-BR']));

    fireEvent.keyDown(document.activeElement ?? dialog, { key: 'Escape' });

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(findMore()).toHaveFocus();
    expect(media.calls.filter((call) => call === 'pause')).toHaveLength(0);
    // FR-008: the panel itself starts no search, and dismissal starts none either.
    expect(searchQueries).toEqual(['pt-BR']);
    expect(screen.getByRole('tablist')).toBeInTheDocument();
  });
});

describe('DEV-593 US3 find subtitles search, groups and provider line', () => {
  const LONG_RELEASE = 'Dune.2021.2160p.UHD.BluRay.REMUX.HDR.HEVC.TrueHD.7.1.Atmos-FRAME';

  function serveCandidates(
    candidates: SubtitleSearchResponse['candidates'],
    extra: Partial<SubtitleSearchResponse> = {},
  ) {
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        return streamResponse([
          settledFrame({ ...SEARCH, ...extra, candidates }, language),
          completedFrame(),
        ]);
      }),
    );
  }

  it('renders the five result columns with the full release name, exact file mark, compact downloads and provider', async () => {
    serveCandidates([
      {
        ...SEARCH.candidates[0],
        candidateId: 'hash-1',
        releaseName: LONG_RELEASE,
        matchPercent: 98,
        downloadCount: 1204,
        hashMatch: true,
      },
    ]);
    renderPlayer();
    openFindDialog();
    await readyPopup();

    expect(
      within(findDialog())
        .getAllByRole('columnheader')
        .map((header) => header.textContent),
    ).toEqual(RESULT_COLUMNS);

    const row = resultCheckbox(LONG_RELEASE).closest('tr') as HTMLElement;
    expect(within(row).getByText(LONG_RELEASE)).toHaveClass('subtitles-tab-release');
    expect(row).toHaveTextContent('98%');
    expect(row).toHaveTextContent(EXACT_FILE_COPY);
    expect(row).toHaveTextContent('1.2k');
    expect(row).toHaveTextContent('OpenSubtitles');
    expect(row).not.toHaveTextContent('Hash match');
  });

  it('ranks match percent then download count inside a group', async () => {
    serveCandidates([
      {
        ...SEARCH.candidates[0],
        candidateId: 'low',
        releaseName: 'Dune.2021.LOW',
        matchPercent: 41,
        downloadCount: 900,
      },
      {
        ...SEARCH.candidates[0],
        candidateId: 'tie-low',
        releaseName: 'Dune.2021.TIE-LOW',
        matchPercent: 80,
        downloadCount: 10,
      },
      {
        ...SEARCH.candidates[0],
        candidateId: 'tie-high',
        releaseName: 'Dune.2021.TIE-HIGH',
        matchPercent: 80,
        downloadCount: 50,
      },
    ]);
    renderPlayer();
    openFindDialog();
    await readyPopup();

    expect(
      within(findDialog())
        .getAllByRole('checkbox')
        .map((box) => box.getAttribute('aria-label')),
    ).toEqual([
      subtitleSelectCandidateLabel('Dune.2021.TIE-HIGH'),
      subtitleSelectCandidateLabel('Dune.2021.TIE-LOW'),
      subtitleSelectCandidateLabel('Dune.2021.LOW'),
    ]);
  });

  it('ranks an explicit hash match first and keeps the existing keys inside each partition', async () => {
    serveCandidates([
      {
        ...SEARCH.candidates[0],
        candidateId: 'broad-high',
        releaseName: 'Dune.2021.WEB-DL.HIGH',
        matchPercent: 97,
        downloadCount: 10,
        hashMatch: false,
      },
      {
        ...SEARCH.candidates[0],
        candidateId: 'hash-low',
        releaseName: 'Dune.2021.REMUX.HASH-LOW',
        matchPercent: 40,
        downloadCount: 900,
        hashMatch: true,
      },
      {
        ...SEARCH.candidates[0],
        candidateId: 'broad-low',
        releaseName: 'Dune.2021.HDCAM.LOW',
        matchPercent: 12,
        downloadCount: 5,
        hashMatch: false,
      },
      {
        ...SEARCH.candidates[0],
        candidateId: 'hash-high',
        releaseName: 'Dune.2021.BLURAY.HASH-HIGH',
        matchPercent: 90,
        downloadCount: 3,
        hashMatch: true,
      },
    ]);
    renderPlayer();
    openFindDialog();
    await readyPopup();

    expect(
      within(findDialog())
        .getAllByRole('checkbox')
        .map((box) => box.getAttribute('aria-label')),
    ).toEqual([
      subtitleSelectCandidateLabel('Dune.2021.BLURAY.HASH-HIGH'),
      subtitleSelectCandidateLabel('Dune.2021.REMUX.HASH-LOW'),
      subtitleSelectCandidateLabel('Dune.2021.WEB-DL.HIGH'),
      subtitleSelectCandidateLabel('Dune.2021.HDCAM.LOW'),
    ]);
  });

  it('toggles a row exactly once per action from the row body, the checkbox and its label', async () => {
    renderPlayer();
    openFindDialog();
    await readyPopup();
    const release = SEARCH.candidates[0].releaseName;
    const row = resultCheckbox(release).closest('tr') as HTMLElement;

    fireEvent.click(row);
    expect(resultCheckbox(release)).toBeChecked();
    fireEvent.click(row);
    expect(resultCheckbox(release)).not.toBeChecked();

    fireEvent.click(within(row).getByText(release));
    expect(resultCheckbox(release)).toBeChecked();
    fireEvent.click(within(row).getByText(release));
    expect(resultCheckbox(release)).not.toBeChecked();

    fireEvent.click(resultCheckbox(release));
    expect(resultCheckbox(release)).toBeChecked();
    fireEvent.click(resultCheckbox(release));
    expect(resultCheckbox(release)).not.toBeChecked();

    // FR-018: no per-row Get button exists.
    expect(within(findDialog()).queryByRole('button', { name: /^Get subtitle / })).toBeNull();
  });

  it('keeps a result this movie already has visible and untickable with On this movie', async () => {
    const release = SEARCH.candidates[0].releaseName;
    const installed: SubtitleTrackDto = {
      id: 'tok-installed',
      label: 'Dune (2021)-pt-BR',
      language: 'pt-BR',
      isDefault: false,
      provider: 'OpenSubtitles',
      releaseName: release,
    };
    serveTracks([...TRACKS, installed]);
    serveCandidates([{ ...SEARCH.candidates[0], releaseName: release }]);
    renderPlayer();
    openFindDialog();
    await readyPopup();

    const checkbox = resultCheckbox(release);
    expect(checkbox).toBeDisabled();
    expect(checkbox.closest('tr')).toHaveTextContent(ON_THIS_MOVIE_COPY);
    fireEvent.click(checkbox.closest('tr') as HTMLElement);
    expect(resultCheckbox(release)).not.toBeChecked();
  });

  it('keeps an out-of-quota result visible with the reset time and untickable', async () => {
    const emptyQuota = { remainingDownloads: 0, resetAtUtc: '2026-03-04T14:32:00+00:00' };
    serveCandidates([SEARCH.candidates[0]], {
      quota: emptyQuota,
      providers: [{ ...SEARCH.providers[0], quota: emptyQuota }],
    });
    renderPlayer();
    openFindDialog();
    await readyPopup();

    const release = SEARCH.candidates[0].releaseName;
    const checkbox = resultCheckbox(release);
    expect(checkbox).toBeDisabled();
    expect(checkbox.closest('tr')).toHaveTextContent(OUT_OF_QUOTA_COPY);
    expect(checkbox.closest('tr')).toHaveTextContent(/Out of quota\. Resets at \d{2}:\d{2}\./);
  });

  it('names the failed provider in the footer line and lists state, reason and downloads left in Details', async () => {
    const ok: SubtitleProviderOutcome = {
      providerId: 'Provider-A',
      state: 'ok',
      reason: 'ok',
      quota: { remainingDownloads: 9, resetAtUtc: null },
    };
    const failed: SubtitleProviderOutcome = {
      providerId: 'Provider-B',
      state: 'failed',
      reason: 'provider_unavailable',
      quota: null,
    };
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        return streamResponse([
          settledFrame(SEARCH, language, ok),
          settledFrame(SEARCH, language, failed),
          completedFrame(2),
        ]);
      }),
    );
    renderPlayer();
    openFindDialog();
    await readyPopup();
    const dialog = within(findDialog());

    await waitFor(() =>
      expect(
        dialog.getByText('2 providers answered · Provider-B not answering'),
      ).toBeInTheDocument(),
    );
    expect(dialog.queryByRole('list', { name: SUBTITLE_PROVIDER_SUMMARY_LABEL })).toBeNull();

    openDetails();
    const list = dialog.getByRole('list', { name: SUBTITLE_PROVIDER_SUMMARY_LABEL });
    expect(within(list).getByText('Provider-A')).toBeInTheDocument();
    expect(within(list).getByText('answered')).toBeInTheDocument();
    expect(within(list).getByText(/Quota: 9 downloads left/)).toBeInTheDocument();
    expect(within(list).getByText('Provider-B')).toBeInTheDocument();
    expect(within(list).getByText('failed: provider_unavailable')).toBeInTheDocument();
    expect(within(list).getByText(SUBTITLE_QUOTA_UNAVAILABLE_COPY)).toBeInTheDocument();
  });

  it('keeps every quota and provider summary out of the panel and below the first result group', async () => {
    renderPlayer();
    openFindDialog();
    await readyPopup();

    const dialog = findDialog();
    const results = dialog.querySelector('.find-subtitles-results') as HTMLElement;
    expect(results.textContent).not.toMatch(/Quota:|answered|Subtitles providers/);
    const panel = document.querySelector('.subtitle-panel') as HTMLElement;
    expect(panel.textContent).not.toMatch(/Quota:|answered|Subtitles providers/);

    openDetails();
    const footer = dialog.querySelector('.find-subtitles-footer') as HTMLElement;
    expect(footer.textContent).toMatch(/answered/);
    expect(footer.textContent).toMatch(/Quota:/);
    expect(
      within(footer).getByRole('list', { name: SUBTITLE_PROVIDER_SUMMARY_LABEL }),
    ).toBeInTheDocument();
    const firstGroup = dialog.querySelector('[data-group-status]') as HTMLElement;
    expect(
      firstGroup.compareDocumentPosition(footer) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
  });

  it('renders provider and release text as literal text and never as markup', async () => {
    const markup = '<img src=x onerror="alert(1)">';
    serveCandidates([{ ...SEARCH.candidates[0], releaseName: markup, providerId: markup }]);
    renderPlayer();
    openFindDialog();
    await readyPopup();

    expect(within(findDialog()).getAllByText(markup).length).toBeGreaterThan(0);
    expect(findDialog().querySelector('img')).toBeNull();
    expect(findDialog().textContent).toContain(markup);
  });

  it('uses the same language names in the tab headings as the popup group headings', async () => {
    renderPlayer();
    await screen.findByText(CATALOG.languages[0].englishName);
    openFindDialog();
    await readyPopup();

    expect(within(region()).getByText(CATALOG.languages[0].englishName)).toBeInTheDocument();
    expect(
      within(groupFor('pt-BR')).getByText(
        subtitleGroupHeading(CATALOG.languages[0], SEARCH.candidates.length),
      ),
    ).toBeInTheDocument();
  });

  it('says a language has no results and offers Retry in the heading of a failed language', async () => {
    serveCatalog({ ...CATALOG, preferredLanguageCodes: ['pt-BR', 'en'] });
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        const language = new URL(request.url).searchParams.get('language') ?? '';
        if (language === 'en') {
          return HttpResponse.json(
            { status: 504, reason: 'provider_timeout' },
            { status: 504, headers: { 'Content-Type': 'application/problem+json' } },
          );
        }
        return streamResponse([
          settledFrame({ ...SEARCH, candidates: [] }, language),
          completedFrame(),
        ]);
      }),
    );
    renderPlayer();
    openFindDialog();

    expect(await within(findDialog()).findByText(SUBTITLE_NO_RESULTS_COPY)).toBeInTheDocument();
    await waitFor(() =>
      expect(
        within(groupFor('en')).getByRole('button', {
          name: subtitleRetryLanguageLabel('en'),
        }),
      ).toBeInTheDocument(),
    );
    expect(
      within(groupFor('en')).getByText('The subtitle provider timed out.'),
    ).toBeInTheDocument();
  });

  it('ignores a late provider answer from a dismissed popup for the same movie', async () => {
    let calls = 0;
    let releaseLate!: () => void;
    const gate = new Promise<void>((resolve) => {
      releaseLate = resolve;
    });
    server.use(
      http.get('*/api/movies/:id/subtitles/search', ({ request }) => {
        calls += 1;
        const attempt = calls;
        const language = new URL(request.url).searchParams.get('language') ?? '';
        const frame = settledFrame(SEARCH, language, undefined, [
          {
            ...SEARCH.candidates[0],
            candidateId: `attempt-${attempt}`,
            releaseName: attempt === 1 ? 'Dune.2021.LATE' : 'Dune.2021.FRESH',
          },
        ]);
        if (attempt > 1) return streamResponse([frame, completedFrame()]);
        const encoder = new TextEncoder();
        const body = new ReadableStream<Uint8Array>({
          async start(controller) {
            await gate;
            controller.enqueue(encoder.encode(frame));
            controller.close();
          },
        });
        return new HttpResponse(body, { status: 200, headers: SSE_HEADERS });
      }),
    );

    renderPlayer();
    openFindDialog();
    await waitFor(() => expect(calls).toBe(1));
    fireEvent.keyDown(document, { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    openFindDialog();
    expect(await screen.findByText('Dune.2021.FRESH')).toBeInTheDocument();
    await act(async () => {
      releaseLate();
      await sleep(120);
    });

    expect(screen.getByText('Dune.2021.FRESH')).toBeInTheDocument();
    expect(screen.queryByText('Dune.2021.LATE')).toBeNull();
  });

  it('stacks rows below about 36rem while keeping header associations and checkbox names', async () => {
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

    renderPlayer();
    openFindDialog();
    await readyPopup();
    await act(async () => {
      window.dispatchEvent(new Event('resize'));
    });

    await waitFor(() => expect(findDialog()).toHaveAttribute('data-find-dialog-size', 'narrow'));
    expect(findDialog().querySelector('.find-subtitles-results')).toHaveClass(
      'find-subtitles-results-narrow',
    );
    expect(findDialog().querySelectorAll('th[scope="col"]')).toHaveLength(RESULT_COLUMNS.length);
    expect(resultCheckbox(SEARCH.candidates[0].releaseName)).toBeEnabled();
  });
});

describe('DEV-593 US4 viewer-submitted serial batch and activation', () => {
  const SUBMIT_LABEL = /^(Download and play|Download \d+)$/;

  const published: SubtitleTrackDto[] = SEARCH.candidates.map((candidate) => ({
    id: `published-${candidate.candidateId}`,
    label: `Published ${candidate.releaseName}`,
    language: candidate.language,
    isDefault: false,
    provider: null,
    releaseName: null,
  }));

  /** Serves one published track per candidate so activation and the track list are observable. */
  function servePublishedDownloads(trackOf: (candidateId: string) => SubtitleTrackDto) {
    server.use(
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloadBodies.push(body);
        return HttpResponse.json(
          { ...DOWNLOADED, track: trackOf(body.candidateId) },
          { status: 201 },
        );
      }),
    );
  }

  it('shows the download bar only with a ticked row, with the count, the spend and the one-row label', async () => {
    renderPlayer();
    await openResults();

    expect(findDialog().querySelector('[data-find-download-bar]')).toBeNull();

    fireEvent.click(resultCheckbox(SEARCH.candidates[0].releaseName));

    const bar = findDialog().querySelector('[data-find-download-bar]');
    expect(bar).toHaveTextContent(subtitleSelectedCountCopy(1));
    expect(bar).toHaveTextContent(subtitleSelectedSpendCopy('OpenSubtitles', 1, 98));
    expect(
      within(findDialog()).getByRole('button', { name: DOWNLOAD_AND_PLAY_COPY }),
    ).toBeEnabled();

    fireEvent.click(resultCheckbox(SEARCH.candidates[1].releaseName));
    expect(within(findDialog()).getByRole('button', { name: downloadLabel(2) })).toBeEnabled();
  });

  it('omits the metered spend line when the provider quota is unknown', async () => {
    serveSearch({
      ...SEARCH,
      quota: { remainingDownloads: null, resetAtUtc: null },
      providers: [
        { ...SEARCH.providers[0], quota: { remainingDownloads: null, resetAtUtc: null } },
      ],
    });
    renderPlayer();
    await openResults();

    fireEvent.click(resultCheckbox(SEARCH.candidates[0].releaseName));

    const bar = findDialog().querySelector('[data-find-download-bar]');
    expect(bar).toHaveTextContent(subtitleSelectedCountCopy(1));
    expect(bar?.querySelector('.find-download-spend')).toBeNull();
  });

  it('runs the ticked rows serially in display order with per-row states and batch progress', async () => {
    const order: string[] = [];
    server.use(
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloadBodies.push(body);
        order.push(`start:${body.candidateId}`);
        await sleep(30);
        order.push(`end:${body.candidateId}`);
        return HttpResponse.json(
          { ...DOWNLOADED, track: { ...DOWNLOADED.track, id: `track-${body.candidateId}` } },
          { status: 201 },
        );
      }),
    );

    renderPlayer();
    await openResults();
    const [first, second] = SEARCH.candidates;
    fireEvent.click(resultCheckbox(first.releaseName));
    fireEvent.click(resultCheckbox(second.releaseName));
    fireEvent.click(within(findDialog()).getByRole('button', { name: downloadLabel(2) }));

    expect(
      within(popupRow(first.releaseName)).getByText(SUBTITLE_BATCH_WAITING_COPY),
    ).toBeInTheDocument();

    await waitFor(() => expect(downloadBodies).toEqual([{ candidateId: first.candidateId }]));
    expect(await within(findDialog()).findByText(batchProgressCopy(1, 2))).toBeInTheDocument();

    await waitFor(() => expect(order).toHaveLength(4));
    expect(order).toEqual([
      `start:${first.candidateId}`,
      `end:${first.candidateId}`,
      `start:${second.candidateId}`,
      `end:${second.candidateId}`,
    ]);
  });

  it('keeps the popup open on a failed row, marks successes On this movie and refreshes once', async () => {
    server.use(
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloadBodies.push(body);
        if (body.candidateId === 'cand-82') {
          return HttpResponse.json(
            { status: 502, reason: 'provider_unavailable' },
            { status: 502, headers: { 'Content-Type': 'application/problem+json' } },
          );
        }
        return HttpResponse.json(
          {
            ...DOWNLOADED,
            track: published.find((track) => track.id === `published-${body.candidateId}`),
          },
          { status: 201 },
        );
      }),
    );
    renderPlayer();
    await openResults();
    const before = trackListRequests.filter((id) => id === '1').length;

    for (const candidate of SEARCH.candidates) {
      fireEvent.click(resultCheckbox(candidate.releaseName));
    }
    fireEvent.click(within(findDialog()).getByRole('button', { name: downloadLabel(3) }));

    await waitFor(() => expect(downloadBodies).toHaveLength(3));
    expect(findDialog()).toBeInTheDocument();
    expect(
      within(popupRow('Dune.2021.1080p.BluRay.x264-GROUP')).getByText(ON_THIS_MOVIE_COPY),
    ).toBeInTheDocument();
    expect(
      within(popupRow('Dune.2021.WEB-DL.H264-OTHER')).getByText(
        new RegExp(`^${SUBTITLE_BATCH_FAILED_COPY}`),
      ),
    ).toBeInTheDocument();
    await waitFor(() =>
      expect(trackListRequests.filter((id) => id === '1')).toHaveLength(before + 1),
    );
  });

  it('closes the popup when every row succeeded and activates the first successful row', async () => {
    let listCalls = 0;
    server.use(
      http.get('*/api/movies/:id/subtitles', () => {
        listCalls += 1;
        return HttpResponse.json(listCalls === 1 ? TRACKS : [...published, ...TRACKS], {
          status: 200,
        });
      }),
    );
    servePublishedDownloads(
      (candidateId) =>
        published.find((track) => track.id === `published-${candidateId}`) as SubtitleTrackDto,
    );

    renderPlayer();
    await openResults();
    for (const candidate of SEARCH.candidates) {
      fireEvent.click(resultCheckbox(candidate.releaseName));
    }
    fireEvent.click(within(findDialog()).getByRole('button', { name: downloadLabel(3) }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(listCalls).toBe(2);
    for (const track of published) {
      expect(within(region()).getByRole('radio', { name: track.label })).toBeInTheDocument();
    }
    const checked = within(region())
      .getAllByRole('radio')
      .filter((radio) => radio.getAttribute('aria-checked') === 'true');
    expect(checked.map((radio) => radio.getAttribute('aria-label'))).toEqual([published[0].label]);
    expect(media.calls).not.toContain('pause');
  });

  it('keeps a submitted batch running after dismissal and shows its progress on reopen', async () => {
    let releaseSecond!: () => void;
    const secondGate = new Promise<void>((resolve) => {
      releaseSecond = resolve;
    });
    server.use(
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloadBodies.push(body);
        if (downloadBodies.length === 2) await secondGate;
        return HttpResponse.json(
          {
            ...DOWNLOADED,
            track: published.find((track) => track.id === `published-${body.candidateId}`),
          },
          { status: 201 },
        );
      }),
    );
    renderPlayer();
    await openResults();
    const before = trackListRequests.filter((id) => id === '1').length;

    fireEvent.click(resultCheckbox(SEARCH.candidates[0].releaseName));
    fireEvent.click(resultCheckbox(SEARCH.candidates[1].releaseName));
    fireEvent.click(within(findDialog()).getByRole('button', { name: downloadLabel(2) }));

    await waitFor(() => expect(downloadBodies).toHaveLength(1));
    fireEvent.keyDown(document, { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    openFindDialog();
    await readyPopup();
    await waitFor(() =>
      expect(within(findDialog()).getByText(batchProgressCopy(1, 2))).toBeInTheDocument(),
    );
    // FR-026: reopening renders the running batch and cannot submit a duplicate.
    expect(within(findDialog()).queryByRole('button', { name: SUBMIT_LABEL })).toBeNull();
    expect(downloadBodies).toHaveLength(2);

    await act(async () => {
      releaseSecond();
      await secondGate;
    });
    await waitFor(() => expect(downloadBodies).toHaveLength(2));
    expect(downloadBodies).toHaveLength(2);
    await waitFor(() =>
      expect(trackListRequests.filter((id) => id === '1')).toHaveLength(before + 1),
    );
  });

  it('never downloads automatically and never mutates a newly shown movie', async () => {
    servePublishedDownloads(() => DOWNLOADED.track);
    const view = renderPlayer();
    await openResults();
    await act(async () => {
      await sleep(60);
    });
    expect(downloadBodies).toEqual([]);

    fireEvent.click(resultCheckbox(SEARCH.candidates[0].releaseName));
    await act(async () => {
      await sleep(30);
    });
    expect(downloadBodies).toEqual([]);

    fireEvent.click(within(findDialog()).getByRole('button', { name: DOWNLOAD_AND_PLAY_COPY }));
    await waitFor(() => expect(downloadBodies).toHaveLength(1));
    view.rerender(<BrowserPlayer title="Dune" movieId={2} streamUrl="/api/movies/2/stream" />);
    await waitFor(() => expect(trackListRequests).toContain('2'));
    await act(async () => {
      await sleep(120);
    });
    expect(downloadBodies).toHaveLength(1);
    expect(trackListRequests.filter((id) => id === '2')).toHaveLength(1);
  });
});

describe('DEV-593 US5 keyboard-only flow and screen-reader proof', () => {
  /**
   * jsdom models the native keyboard semantics this story depends on — Space on a checkbox,
   * Enter on the track radios, Tab containment, Escape and arrow-key suppression — but it does
   * not synthesize a native button's Enter/Space activation click. Every control below is
   * reached and focused through the keyboard order and then activated on the focused element;
   * the real browser activation is proven by `web/e2e/dev593-find-subtitles-dialog.e2e.ts`.
   */
  function pressOn(element: HTMLElement, key: string): void {
    fireEvent.keyDown(element, { key });
    fireEvent.keyUp(element, { key });
  }

  function dialogTitle(): string {
    return `${FIND_SUBTITLES_COPY} · Dune`;
  }

  it('reaches every control from the keyboard, downloads two rows and dismisses the kept-open popup with Escape', async () => {
    server.use(
      http.post('*/api/movies/:id/subtitles/download', async ({ request }) => {
        const body = (await request.json()) as { candidateId: string };
        downloadBodies.push(body);
        if (body.candidateId === SEARCH.candidates[1].candidateId) {
          return HttpResponse.json(
            { status: 502, reason: 'provider_unavailable' },
            { status: 502, headers: { 'Content-Type': 'application/problem+json' } },
          );
        }
        return HttpResponse.json(
          { ...DOWNLOADED, track: { ...DOWNLOADED.track, id: `track-${body.candidateId}` } },
          { status: 201 },
        );
      }),
    );

    renderPlayer();
    await screen.findByRole('radio', { name: TRACKS[0].label });

    // Choose an installed track without a pointer: the roving radio answers Enter itself.
    const track = within(region()).getByRole('radio', { name: TRACKS[1].label });
    track.focus();
    pressOn(track, 'Enter');
    await waitFor(() =>
      expect(within(region()).getByRole('radio', { name: TRACKS[1].label })).toHaveAttribute(
        'aria-checked',
        'true',
      ),
    );

    const findMore = screen.getByRole('button', { name: SUBTITLE_FIND_MORE_COPY });
    findMore.focus();
    expect(findMore).toHaveFocus();
    fireEvent.click(findMore);

    const dialog = await screen.findByRole('dialog', { name: dialogTitle() });
    await readyPopup();
    await waitFor(() => expect(dialog.contains(document.activeElement)).toBe(true));

    // Tab stays inside the popup and reaches the result ticks in DOM order.
    pressOn(document.activeElement as HTMLElement, 'Tab');
    expect(dialog.contains(document.activeElement)).toBe(true);

    const first = resultCheckbox(SEARCH.candidates[0].releaseName);
    const second = resultCheckbox(SEARCH.candidates[1].releaseName);
    first.focus();
    pressOn(first, ' ');
    second.focus();
    pressOn(second, ' ');
    expect(first).toBeChecked();
    expect(second).toBeChecked();
    expect(findDialog().querySelector('.find-download-count')).toHaveTextContent(
      subtitleSelectedCountCopy(2),
    );

    const submit = within(findDialog()).getByRole('button', { name: downloadLabel(2) });
    submit.focus();
    expect(submit).toHaveFocus();
    fireEvent.click(submit);

    await waitFor(() => expect(downloadBodies).toHaveLength(2));
    // FR-025: a failed row keeps the popup open, so Escape is the dismissal in this flow.
    await waitFor(() =>
      expect(
        within(popupRow(SEARCH.candidates[1].releaseName)).getByText(
          new RegExp(`^${SUBTITLE_BATCH_FAILED_COPY}`),
        ),
      ).toBeInTheDocument(),
    );
    expect(findDialog()).toBe(dialog);

    media.calls.length = 0;
    pressOn(document.activeElement as HTMLElement, 'Escape');

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(findMore).toHaveFocus();
    expect(media.calls).not.toContain('pause');
    expect(screen.getByRole('tablist')).toBeInTheDocument();
  });

  it('skips disabled ticks while tabbing forward and back', async () => {
    serveSearch({
      ...SEARCH,
      quota: { remainingDownloads: 0, resetAtUtc: null },
      providers: [{ ...SEARCH.providers[0], quota: { remainingDownloads: 0, resetAtUtc: null } }],
    });
    renderPlayer();
    await openResults();

    const blocked = resultCheckbox(SEARCH.candidates[0].releaseName);
    expect(blocked).toBeDisabled();

    const dialog = findDialog();
    languageSelect().focus();
    for (let step = 0; step < 8; step += 1) {
      fireEvent.keyDown(document.activeElement as HTMLElement, { key: 'Tab' });
      const focused = document.activeElement as HTMLElement;
      expect(dialog.contains(focused)).toBe(true);
      expect((focused as HTMLButtonElement).disabled).not.toBe(true);
    }
    for (let step = 0; step < 8; step += 1) {
      fireEvent.keyDown(document.activeElement as HTMLElement, { key: 'Tab', shiftKey: true });
      const focused = document.activeElement as HTMLElement;
      expect(dialog.contains(focused)).toBe(true);
      expect((focused as HTMLButtonElement).disabled).not.toBe(true);
    }
    expect(blocked).not.toHaveFocus();
  });

  it('announces the dialog, labels every tick and announces the selected count below about 36rem', async () => {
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

    renderPlayer();
    await openResults();
    await act(async () => {
      window.dispatchEvent(new Event('resize'));
    });

    const dialog = findDialog();
    await waitFor(() => expect(dialog).toHaveAttribute('data-find-dialog-size', 'narrow'));
    expect(dialog).toHaveAttribute('aria-modal', 'true');
    expect(within(dialog).getByRole('heading', { name: dialogTitle() })).toBeInTheDocument();
    expect(dialog.contains(document.activeElement)).toBe(true);

    // FR-030: every tick keeps its accessible name in the stacked narrow layout.
    for (const candidate of SEARCH.candidates) {
      expect(resultCheckbox(candidate.releaseName)).toHaveAccessibleName(
        subtitleSelectCandidateLabel(candidate.releaseName),
      );
    }
    // FR-030 / FR-017: the header associations survive the stacked rows.
    expect(dialog.querySelectorAll('th[scope="col"]')).toHaveLength(RESULT_COLUMNS.length);

    fireEvent.click(resultCheckbox(SEARCH.candidates[0].releaseName));
    fireEvent.click(resultCheckbox(SEARCH.candidates[1].releaseName));

    const announcement = dialog.querySelector('.find-download-count');
    expect(announcement).toHaveTextContent(subtitleSelectedCountCopy(2));
    expect(announcement).toHaveAttribute('aria-live', 'polite');
    expect(announcement).toHaveAttribute('aria-atomic', 'true');
    // the batch control itself carries the selected count in its accessible name (FR-022)
    expect(within(dialog).getByRole('button', { name: downloadLabel(2) })).toBeInTheDocument();
  });
});
