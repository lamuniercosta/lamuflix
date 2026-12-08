import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { renderHook, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { createElement, type ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { problemDetails } from '../../mocks/fixtures';
import { server } from '../../test/server';
import {
  OutsideLibraryError,
  outsideLibraryQueryKey,
  useOutsideLibraryRecommendations,
} from './outsideLibraryApi';
import type { OutsideLibraryCard, OutsideLibraryResponse } from './outsideLibraryApi';

const card: OutsideLibraryCard = {
  tmdbId: 945961,
  title: 'Outside Library Movie',
  releaseYear: 1995,
  posterPath: null,
  reason: 'Recommended for Heat and Collateral',
};

const response: OutsideLibraryResponse = { batch: 1, cards: [card] };
const emptyResponse: OutsideLibraryResponse = { batch: 1, cards: [] };

function renderDiscovery(existingClient?: QueryClient) {
  const queryClient =
    existingClient ?? new QueryClient({ defaultOptions: { queries: { retry: false } } });
  function Wrapper({ children }: { children: ReactNode }) {
    return createElement(QueryClientProvider, { client: queryClient }, children);
  }
  return {
    ...renderHook(() => useOutsideLibraryRecommendations(1), { wrapper: Wrapper }),
    queryClient,
  };
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe('useOutsideLibraryRecommendations', () => {
  it('fetches the separate not-in-library route with the generated client', async () => {
    // arrange
    let path: string | null = null;
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        path = new URL(request.url).pathname;
        return HttpResponse.json(response);
      }),
    );

    // act
    const { result } = renderDiscovery();
    await waitFor(() => expect(result.current.isSuccess).toBe(true));

    // assert
    expect(path).toBe('/api/recommendations/not-in-library');
    expect(result.current.data).toEqual(response);
  });

  it('accepts the TMDb-disabled API 200 empty envelope', async () => {
    // arrange
    server.use(
      http.get('*/api/recommendations/not-in-library', () => HttpResponse.json(emptyResponse)),
    );

    // act
    const { result } = renderDiscovery();
    await waitFor(() => expect(result.current.isSuccess).toBe(true));

    // assert
    expect(result.current.data).toEqual(emptyResponse);
  });

  it('accepts the blank-ApiKey API 200 empty envelope', async () => {
    // arrange
    server.use(
      http.get('*/api/recommendations/not-in-library', () => HttpResponse.json(emptyResponse)),
    );

    // act
    const { result } = renderDiscovery();
    await waitFor(() => expect(result.current.isSuccess).toBe(true));

    // assert
    expect(result.current.data).toEqual(emptyResponse);
  });

  it('does not retry a failed discovery request and exposes its status', async () => {
    // arrange
    let calls = 0;
    server.use(
      http.get('*/api/recommendations/not-in-library', () => {
        calls += 1;
        return HttpResponse.json(problemDetails(503), { status: 503 });
      }),
    );

    // act
    const { result } = renderDiscovery();
    await waitFor(() => expect(result.current.isError).toBe(true));

    // assert
    await waitFor(() => expect(result.current.failureCount).toBe(1));
    expect(calls).toBe(1);
    expect(result.current.error).toBeInstanceOf(OutsideLibraryError);
    expect(result.current.error?.status).toBe(503);
  });

  it('sends the requested batch and consumes the generated envelope', async () => {
    // arrange
    let requestedBatch: string | null = null;
    const batchTwo: OutsideLibraryResponse = { batch: 2, cards: [card] };
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        requestedBatch = new URL(request.url).searchParams.get('batch');
        return HttpResponse.json(batchTwo);
      }),
    );
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    function Wrapper({ children }: { children: ReactNode }) {
      return createElement(QueryClientProvider, { client: queryClient }, children);
    }

    // act
    const { result } = renderHook(() => useOutsideLibraryRecommendations(2), { wrapper: Wrapper });

    // assert
    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(requestedBatch).toBe('2');
    expect(result.current.data).toEqual(batchTwo);
    expect(queryClient.getQueryData(outsideLibraryQueryKey(2))).toEqual(batchTwo);
  });

  it('keys cached responses by batch so later requests do not overwrite earlier batches', async () => {
    // arrange
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        const batch = Number(new URL(request.url).searchParams.get('batch') ?? '1');
        return HttpResponse.json({
          batch,
          cards: [{ ...card, tmdbId: batch, title: `Batch ${batch} Movie` }],
        } satisfies OutsideLibraryResponse);
      }),
    );
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    function Wrapper({ children }: { children: ReactNode }) {
      return createElement(QueryClientProvider, { client: queryClient }, children);
    }

    // act
    const first = renderHook(() => useOutsideLibraryRecommendations(1), { wrapper: Wrapper });
    await waitFor(() => expect(first.result.current.isSuccess).toBe(true));
    const second = renderHook(() => useOutsideLibraryRecommendations(2), { wrapper: Wrapper });

    // assert
    await waitFor(() => expect(second.result.current.isSuccess).toBe(true));
    expect(queryClient.getQueryData(outsideLibraryQueryKey(1))).toEqual({
      batch: 1,
      cards: [{ ...card, tmdbId: 1, title: 'Batch 1 Movie' }],
    });
    expect(queryClient.getQueryData(outsideLibraryQueryKey(2))).toEqual({
      batch: 2,
      cards: [{ ...card, tmdbId: 2, title: 'Batch 2 Movie' }],
    });
  });

  it('keeps a query identity independent of the For You grid', async () => {
    // arrange
    server.use(http.get('*/api/recommendations/not-in-library', () => HttpResponse.json(response)));
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    queryClient.setQueryData(['forYou', 10], [{ id: 7, title: 'The Batman' }]);

    // act
    const { result } = renderDiscovery(queryClient);
    await waitFor(() => expect(result.current.isSuccess).toBe(true));

    // assert
    expect(outsideLibraryQueryKey(1)).toEqual(['outsideLibraryRecommendations', 1]);
    expect(queryClient.getQueryData(outsideLibraryQueryKey(1))).toEqual(response);
    expect(queryClient.getQueryData(['forYou', 10])).toEqual([{ id: 7, title: 'The Batman' }]);
  });
});
