import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { renderHook, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { createElement, type ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { components } from '../../api/types';
import { problemDetails } from '../../mocks/fixtures';
import { server } from '../../test/server';
import { fetchForYouRows, forYouRowsQueryKey, useForYouRows } from './forYouApi';

type MovieSummary = components['schemas']['MovieSummaryResponse'];
type RowsEnvelope = components['schemas']['RecommendationRowsDto'];

function makeMovie(id: number): MovieSummary {
  return {
    id,
    title: `Movie ${id}`,
    posterUrl: null,
    releaseYear: null,
    runtime: null,
    imdbRating: null,
    enrichmentStatus: 'Enriched',
    isInWatchlist: false,
    isWatched: false,
    isNotInterested: false,
    review: 'none',
    failureCategory: null,
    failureMessage: null,
  };
}

function rowsBody(rowCount = 2): RowsEnvelope {
  return {
    hasSeeds: true,
    rows: Array.from({ length: rowCount }, (_, index) => ({
      key: `row-${index + 1}`,
      kind: 'recent' as const,
      rewatch: false,
      subject: null,
      seeAll: null,
      items: [{ movie: makeMovie(index + 1), evidence: 'Same genres: Drama' }],
    })),
  };
}

function renderForYouRows(existingClient?: QueryClient) {
  const queryClient =
    existingClient ?? new QueryClient({ defaultOptions: { queries: { retry: false } } });
  function Wrapper({ children }: { children: ReactNode }) {
    return createElement(QueryClientProvider, { client: queryClient }, children);
  }
  return { ...renderHook(() => useForYouRows(), { wrapper: Wrapper }), queryClient };
}

function rowsHandler(body: RowsEnvelope, onCall?: () => void) {
  return http.get('*/api/recommendations/rows', () => {
    onCall?.();
    return HttpResponse.json(body);
  });
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe('useForYouRows', () => {
  it('fetches the rows envelope once per mount', async () => {
    let calls = 0;
    server.use(
      rowsHandler(rowsBody(), () => {
        calls += 1;
      }),
    );

    const { result } = renderForYouRows();
    await waitFor(() => expect(result.current.isSuccess).toBe(true));

    expect(calls).toBe(1);
    expect(result.current.data).toEqual(rowsBody());
  });

  it('uses the forYouRows key with the ticket lifecycle options', async () => {
    server.use(rowsHandler(rowsBody()));

    const { result, queryClient } = renderForYouRows();
    await waitFor(() => expect(result.current.isSuccess).toBe(true));

    expect(forYouRowsQueryKey).toEqual(['forYouRows']);
    const query = queryClient.getQueryCache().find({ queryKey: ['forYouRows'], exact: true });
    expect(query).toBeDefined();
    const options = query?.options as unknown as Record<string, unknown>;
    expect(options.staleTime).toBe(Infinity);
    expect(options.refetchOnWindowFocus).toBe(false);
    expect(options.refetchOnMount).toBe('always');
    expect(queryClient.getQueryData(['forYouRows'])).toEqual(rowsBody());
  });

  it('does not refetch when the window regains focus', async () => {
    let calls = 0;
    server.use(
      rowsHandler(rowsBody(), () => {
        calls += 1;
      }),
    );

    const { result } = renderForYouRows();
    await waitFor(() => expect(result.current.isSuccess).toBe(true));

    window.dispatchEvent(new Event('focus'));
    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(calls).toBe(1);
  });

  it('refetches on a fresh mount', async () => {
    let calls = 0;
    server.use(
      rowsHandler(rowsBody(), () => {
        calls += 1;
      }),
    );

    const first = renderForYouRows();
    await waitFor(() => expect(first.result.current.isSuccess).toBe(true));
    first.unmount();

    const second = renderForYouRows(first.queryClient);
    await waitFor(() => expect(second.result.current.isSuccess).toBe(true));

    expect(calls).toBe(2);
  });

  it('forwards the query cancellation signal to the request', async () => {
    const requestSignals: AbortSignal[] = [];
    const fetch = globalThis.fetch;
    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const request = input instanceof Request ? input : new Request(input);
      requestSignals.push(request.signal);
      return fetch(request);
    });
    let release: () => void = () => {};
    const gate = new Promise<void>((resolve) => {
      release = resolve;
    });
    server.use(
      http.get('*/api/recommendations/rows', async () => {
        await gate;
        return HttpResponse.json(rowsBody());
      }),
    );

    const { queryClient, unmount } = renderForYouRows();
    await waitFor(() => expect(requestSignals).toHaveLength(1));
    void queryClient.cancelQueries({ queryKey: forYouRowsQueryKey });

    await waitFor(() => expect(requestSignals[0].aborted).toBe(true));
    release();
    unmount();
  });

  it('does not retry a failed rows request', async () => {
    let calls = 0;
    server.use(
      http.get('*/api/recommendations/rows', () => {
        calls += 1;
        return HttpResponse.json(problemDetails(500), { status: 500 });
      }),
    );

    const { result } = renderForYouRows();
    await waitFor(() => expect(result.current.isError).toBe(true));

    await waitFor(() => expect(result.current.failureCount).toBe(1));
    expect(calls).toBe(1);
  });
});

describe('fetchForYouRows', () => {
  it('returns the typed rows envelope', async () => {
    server.use(rowsHandler(rowsBody(1)));

    const data = await fetchForYouRows();

    expect(data.hasSeeds).toBe(true);
    expect(data.rows[0].key).toBe('row-1');
    expect(data.rows[0].items[0].evidence).toBe('Same genres: Drama');
    expect(data.rows[0].items[0].movie.title).toBe('Movie 1');
  });
});
