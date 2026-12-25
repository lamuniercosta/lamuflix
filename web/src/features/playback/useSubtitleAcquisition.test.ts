import { act, renderHook, waitFor } from '@testing-library/react';
import { useLayoutEffect } from 'react';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { server } from '../../test/server';
import { useSubtitleAcquisition } from './useSubtitleAcquisition';

const SCHEDULER_SLICE_MS = 5;

function frame(event: string, data: unknown): Uint8Array {
  return new TextEncoder().encode(`event: ${event}\ndata: ${JSON.stringify(data)}\n\n`);
}

function settled(execution: number): Uint8Array {
  return frame('providerSettled', {
    provider: { providerId: 'OpenSubtitles', state: 'ok', reason: 'ok', quota: null },
    candidates: [
      {
        candidateId: `execution-${String(execution)}`,
        language: 'en',
        releaseName: 'Dune.2021.1080p',
        matchPercent: 96,
        downloadCount: 10,
        providerId: 'OpenSubtitles',
        hashMatch: false,
      },
    ],
    downloadAvailability: { enabled: true, reason: '' },
  });
}

type Row = [candidateId: string, releaseName: string];

function answer(providerId: string, rows: Row[], state = 'ok'): Uint8Array {
  return frame('providerSettled', {
    provider: { providerId, state, reason: state, quota: null },
    candidates: rows.map(([candidateId, releaseName]) => ({
      candidateId,
      language: 'en',
      releaseName,
      matchPercent: 90,
      downloadCount: 10,
      providerId,
      hashMatch: false,
    })),
    downloadAvailability: { enabled: true, reason: '' },
  });
}

const completed = frame('searchCompleted', { settledProviderCount: 1 });

function sleep(milliseconds: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, milliseconds));
}

function outlastSchedulerSlice(): void {
  const until = performance.now() + SCHEDULER_SLICE_MS * 2;
  while (performance.now() < until);
}

function serveCatalog(gate: Promise<void> = Promise.resolve()): void {
  server.use(
    http.get('*/api/subtitles/languages', async () => {
      await gate;
      return HttpResponse.json({
        defaultLanguage: 'en',
        languages: [{ code: 'en', englishName: 'English', nativeName: 'English' }],
        preferredLanguageCodes: ['en'],
      });
    }),
  );
}

/** Answers each search from an in-memory stream the test drives, one controller per request. */
function interceptSearches(): ReadableStreamDefaultController<Uint8Array>[] {
  const searches: ReadableStreamDefaultController<Uint8Array>[] = [];
  const passThrough = globalThis.fetch;
  vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
    const url = input instanceof Request ? input.url : String(input);
    if (!url.includes('/subtitles/search')) return passThrough(input, init);
    const body = new ReadableStream<Uint8Array>({
      start(controller) {
        searches.push(controller);
      },
    });
    return Promise.resolve(
      new Response(body, { headers: { 'Content-Type': 'text/event-stream' } }),
    );
  });
  return searches;
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe('useSubtitleAcquisition search start', () => {
  it('searches once when the stream ends between the settled commit and its passive effects', async () => {
    serveCatalog();
    const searches = interceptSearches();
    let ended = false;
    const { result } = renderHook(() => {
      const acquisition = useSubtitleAcquisition(1);
      const group = acquisition.searchGroups[0];
      useLayoutEffect(() => {
        if (ended || group?.status !== 'searching' || group.candidates.length === 0) return;
        ended = true;
        searches[0].enqueue(completed);
        searches[0].close();
        outlastSchedulerSlice();
      }, [group]);
      return acquisition;
    });
    await waitFor(() => expect(searches).toHaveLength(1));

    searches[0].enqueue(settled(1));
    await waitFor(() => expect(ended).toBe(true));
    await sleep(50);
    searches[1]?.enqueue(settled(2));
    searches[1]?.enqueue(completed);
    searches[1]?.close();
    await sleep(50);

    expect(result.current.searchGroups[0].status).toBe('ready');
    expect(
      result.current.searchGroups[0].candidates.map((candidate) => candidate.releaseName),
    ).toEqual(['Dune.2021.1080p']);
    expect(searches).toHaveLength(1);
  });

  it('starts no search for the new movie until its own sessions are seeded', async () => {
    serveCatalog();
    const searches = interceptSearches();
    const { result, rerender } = renderHook(({ movieId }) => useSubtitleAcquisition(movieId), {
      initialProps: { movieId: 1 },
    });
    await waitFor(() => expect(searches).toHaveLength(1));

    let releaseCatalog!: () => void;
    const catalogGate = new Promise<void>((resolve) => {
      releaseCatalog = resolve;
    });
    serveCatalog(catalogGate);
    rerender({ movieId: 2 });
    await sleep(50);
    expect(searches).toHaveLength(1);

    releaseCatalog();
    await waitFor(() => expect(searches).toHaveLength(2));
    searches[1].enqueue(settled(2));
    searches[1].enqueue(completed);
    searches[1].close();

    await waitFor(() => expect(result.current.searchGroups[0]?.status).toBe('ready'));
    expect(result.current.candidates.map((candidate) => candidate.candidateId)).toEqual([
      'execution-2',
    ]);
  });
});

describe('useSubtitleAcquisition retry', () => {
  async function openInterrupted(...frames: Uint8Array[]) {
    serveCatalog();
    const searches = interceptSearches();
    const { result } = renderHook(() => useSubtitleAcquisition(1));
    await waitFor(() => expect(searches).toHaveLength(1));
    frames.forEach((item) => searches[0].enqueue(item));
    searches[0].close();
    await waitFor(() => expect(result.current.searchGroups[0]?.status).toBe('incomplete'));

    const searchAgain = async (start: () => void, ...next: Uint8Array[]) => {
      const count = searches.length;
      act(start);
      await waitFor(() => expect(searches).toHaveLength(count + 1));
      next.forEach((item) => searches[count].enqueue(item));
      searches[count].enqueue(completed);
      searches[count].close();
      await waitFor(() => expect(result.current.searchGroups[0].status).toBe('ready'));
    };
    const ids = () => result.current.candidates.map((candidate) => candidate.candidateId).sort();
    return { result, searchAgain, ids };
  }

  it.each(['retrySearch', 'addLanguage'] as const)(
    'replaces the rows of a provider that answers again after %s',
    async (action) => {
      const { result, searchAgain, ids } = await openInterrupted(
        answer('OpenSubtitles', [
          ['old-1', 'Dune.A'],
          ['old-2', 'Dune.Gone'],
        ]),
      );

      await searchAgain(
        () => result.current[action]('en'),
        answer('OpenSubtitles', [
          ['new-1', 'Dune.A'],
          ['new-2', 'Dune.B'],
        ]),
      );

      expect(ids()).toEqual(['new-1', 'new-2']);
      expect(result.current.searchGroups[0].providers).toHaveLength(1);
    },
  );

  it('keeps the earlier rows of a provider that fails during the retry', async () => {
    const { result, searchAgain, ids } = await openInterrupted(
      answer('OpenSubtitles', [['old-open', 'Dune.A']]),
      answer('SubDL', [['old-subdl', 'Dune.A']]),
    );

    await searchAgain(
      () => result.current.retrySearch('en'),
      answer('OpenSubtitles', [], 'timeout'),
      answer('SubDL', [['new-subdl', 'Dune.A']]),
    );

    expect(ids()).toEqual(['new-subdl', 'old-open']);
    expect(
      result.current.searchGroups[0].providers.map(({ providerId, state }) => [providerId, state]),
    ).toEqual([
      ['OpenSubtitles', 'timeout'],
      ['SubDL', 'ok'],
    ]);
  });

  it('clears the earlier rows of a provider that answers the retry with no results', async () => {
    const { result, searchAgain, ids } = await openInterrupted(
      answer('OpenSubtitles', [['old-1', 'Dune.A']]),
    );

    await searchAgain(() => result.current.retrySearch('en'), answer('OpenSubtitles', []));

    expect(ids()).toEqual([]);
  });

  it('keeps two different files that share a release name', async () => {
    const { result, searchAgain, ids } = await openInterrupted(
      answer('OpenSubtitles', [['old-1', 'Dune.A']]),
    );

    await searchAgain(
      () => result.current.retrySearch('en'),
      answer('OpenSubtitles', [
        ['new-1', 'Dune.A'],
        ['new-2', 'Dune.A'],
      ]),
    );

    expect(ids()).toEqual(['new-1', 'new-2']);
  });

  it('moves a tick to the renewed row and drops the ticks it cannot place', async () => {
    const { result, searchAgain } = await openInterrupted(
      answer('OpenSubtitles', [
        ['old-same', 'Dune.Same'],
        ['old-gone', 'Dune.Gone'],
        ['old-shared', 'Dune.Shared'],
      ]),
      answer('SubDL', [['old-subdl', 'Dune.Same']]),
    );
    act(() => {
      ['old-same', 'old-gone', 'old-shared', 'old-subdl'].forEach(result.current.toggleCandidate);
    });

    await searchAgain(
      () => result.current.retrySearch('en'),
      answer('OpenSubtitles', [
        ['new-same', 'Dune.Same'],
        ['new-shared-1', 'Dune.Shared'],
        ['new-shared-2', 'Dune.Shared'],
      ]),
      answer('SubDL', [], 'failed'),
    );

    expect(result.current.selectedCandidateIds).toEqual(['new-same', 'old-subdl']);
    act(() => result.current.toggleCandidate('new-same'));
    expect(result.current.selectedCandidateIds).toEqual(['old-subdl']);
  });
});
