import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { StrictMode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { components } from '../../api/types';
import { problemDetails } from '../../mocks/fixtures';
import { server } from '../../test/server';
import { __resetMovieFeedbackStore } from '../../library/movieFeedbackStore';
import { __resetWatchlistStore } from '../../library/watchlistStore';
import ForYouPage, { type ForYouPageProps } from './ForYouPage';
import {
  INITIAL_ROW_COUNT,
  REVEAL_STEP,
  SCROLL_THROTTLE_MS,
  SENTINEL_MARGIN_PX,
  SENTINEL_ROOT_MARGIN,
} from './forYouReveal';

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

function rowsBody(rowCount: number, hasSeeds = true): RowsEnvelope {
  return {
    hasSeeds,
    rows: Array.from({ length: rowCount }, (_, index) => ({
      key: `row-${index + 1}`,
      kind: 'recent' as const,
      rewatch: false,
      subject: null,
      seeAll: null,
      items: [{ movie: makeMovie(index + 1), evidence: null }],
    })),
  };
}

function stubRows(rowCount: number, hasSeeds = true) {
  const requests: string[] = [];
  server.use(
    http.get('*/api/recommendations/rows', ({ request }) => {
      requests.push(request.url);
      return HttpResponse.json(rowsBody(rowCount, hasSeeds));
    }),
  );
  return requests;
}

function makeQueryClient() {
  return new QueryClient({ defaultOptions: { queries: { retry: false } } });
}

function renderPage(props: ForYouPageProps = {}) {
  const queryClient = makeQueryClient();
  return {
    ...render(
      <QueryClientProvider client={queryClient}>
        <ForYouPage {...props} />
      </QueryClientProvider>,
    ),
    queryClient,
  };
}

function renderedRowCount(): number {
  return document.querySelectorAll('.for-you-row').length;
}

function skeletonRow(): Element | null {
  return document.querySelector('.for-you-skeleton-row');
}

async function findRows(count: number): Promise<void> {
  await waitFor(() => expect(renderedRowCount()).toBe(count));
}

class MockIntersectionObserver {
  static instances: MockIntersectionObserver[] = [];

  readonly callback: IntersectionObserverCallback;
  readonly options?: IntersectionObserverInit;
  readonly elements: Element[] = [];
  disconnected = false;

  constructor(callback: IntersectionObserverCallback, options?: IntersectionObserverInit) {
    this.callback = callback;
    this.options = options;
    MockIntersectionObserver.instances.push(this);
  }

  observe(element: Element): void {
    this.elements.push(element);
  }

  unobserve(): void {}

  disconnect(): void {
    this.disconnected = true;
  }

  takeRecords(): IntersectionObserverEntry[] {
    return [];
  }

  trigger(): void {
    this.callback(
      [{ isIntersecting: true } as IntersectionObserverEntry],
      this as unknown as IntersectionObserver,
    );
  }

  static latest(): MockIntersectionObserver {
    const instance = MockIntersectionObserver.instances.at(-1);
    if (!instance) {
      throw new Error('No observer instance was created');
    }
    return instance;
  }
}

describe('ForYouPage rows reveal', () => {
  beforeEach(() => {
    __resetMovieFeedbackStore();
    __resetWatchlistStore();
    MockIntersectionObserver.instances = [];
    globalThis.IntersectionObserver =
      MockIntersectionObserver as unknown as typeof IntersectionObserver;
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.useRealTimers();
  });

  it('renders the initial row count with one request, a skeleton row and no end marker', async () => {
    const requests = stubRows(INITIAL_ROW_COUNT + REVEAL_STEP);
    renderPage();

    await findRows(INITIAL_ROW_COUNT);

    expect(requests).toHaveLength(1);
    expect(screen.getByRole('heading', { level: 1, name: 'For You' })).toBeInTheDocument();
    expect(screen.getByText('Movie 1')).toBeInTheDocument();
    expect(screen.queryByText(`Movie ${INITIAL_ROW_COUNT + 1}`)).not.toBeInTheDocument();
    const skeleton = skeletonRow();
    expect(skeleton).not.toBeNull();
    expect(skeleton).toHaveAttribute('aria-hidden', 'true');
    expect(skeleton?.textContent).toBe('');
    expect(screen.queryByText("You've reached the end of your rows.")).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Explore' })).not.toBeInTheDocument();
    expect(MockIntersectionObserver.latest().options?.rootMargin).toBe(SENTINEL_ROOT_MARGIN);
    expect(SENTINEL_ROOT_MARGIN).toContain(`${SENTINEL_MARGIN_PX}px`);
  });

  it('reveals one step per observer trigger, re-arms, and never refetches', async () => {
    const requests = stubRows(20);
    renderPage();
    await findRows(INITIAL_ROW_COUNT);
    const firstObserver = MockIntersectionObserver.latest();

    act(() => {
      firstObserver.trigger();
    });
    await findRows(INITIAL_ROW_COUNT + REVEAL_STEP);

    expect(firstObserver.disconnected).toBe(true);
    expect(MockIntersectionObserver.latest()).not.toBe(firstObserver);
    expect(skeletonRow()).not.toBeNull();
    expect(requests).toHaveLength(1);

    act(() => {
      MockIntersectionObserver.latest().trigger();
    });
    await findRows(20);

    expect(requests).toHaveLength(1);
  });

  it('shows the end marker with the Explore link and drops the skeleton at exhaustion', async () => {
    stubRows(INITIAL_ROW_COUNT + 1);
    renderPage();
    await findRows(INITIAL_ROW_COUNT);
    expect(skeletonRow()).not.toBeNull();

    act(() => {
      MockIntersectionObserver.latest().trigger();
    });
    await findRows(INITIAL_ROW_COUNT + 1);

    expect(skeletonRow()).toBeNull();
    expect(screen.getByText("You've reached the end of your rows.")).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Explore' })).toHaveAttribute('href', '/explore');

    act(() => {
      MockIntersectionObserver.latest().trigger();
    });
    expect(renderedRowCount()).toBe(INITIAL_ROW_COUNT + 1);
  });

  it('reveals only once when both reveal triggers fire together', async () => {
    stubRows(20);
    renderPage();
    await findRows(INITIAL_ROW_COUNT);
    const observer = MockIntersectionObserver.latest();

    act(() => {
      observer.trigger();
      observer.trigger();
    });
    await findRows(INITIAL_ROW_COUNT + REVEAL_STEP);
    expect(renderedRowCount()).toBe(INITIAL_ROW_COUNT + REVEAL_STEP);
  });

  it('reveals through the throttled scroll fallback when the observer stays quiet', async () => {
    const requests = stubRows(20);
    renderPage();
    await findRows(INITIAL_ROW_COUNT);

    vi.useFakeTimers();
    fireEvent.scroll(window);
    fireEvent.scroll(window);
    fireEvent.scroll(window);
    expect(renderedRowCount()).toBe(INITIAL_ROW_COUNT);

    act(() => {
      vi.advanceTimersByTime(SCROLL_THROTTLE_MS);
    });
    vi.useRealTimers();

    await findRows(INITIAL_ROW_COUNT + REVEAL_STEP);
    expect(requests).toHaveLength(1);
  });

  it('shows every row with no skeleton when the feed is under the initial count', async () => {
    stubRows(5);
    renderPage();

    await findRows(5);

    expect(skeletonRow()).toBeNull();
    expect(screen.getByText("You've reached the end of your rows.")).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Explore' })).toHaveAttribute('href', '/explore');
  });

  it('shows the end marker on first paint when the feed is exactly the initial count', async () => {
    stubRows(INITIAL_ROW_COUNT);
    renderPage();

    await findRows(INITIAL_ROW_COUNT);

    expect(skeletonRow()).toBeNull();
    expect(screen.getByText("You've reached the end of your rows.")).toBeInTheDocument();
  });

  it('issues no extra request on reveal or on window focus', async () => {
    const requests = stubRows(20);
    renderPage();
    await findRows(INITIAL_ROW_COUNT);

    act(() => {
      MockIntersectionObserver.latest().trigger();
    });
    await findRows(INITIAL_ROW_COUNT + REVEAL_STEP);

    fireEvent.focus(window);
    await act(async () => {
      await Promise.resolve();
    });
    expect(requests).toHaveLength(1);
  });

  it('keeps the loading copy until the rows response settles', async () => {
    let release: () => void = () => {};
    const gate = new Promise<void>((resolve) => {
      release = resolve;
    });
    server.use(
      http.get('*/api/recommendations/rows', async () => {
        await gate;
        return HttpResponse.json(rowsBody(3));
      }),
    );
    renderPage();

    expect(screen.getByRole('status')).toHaveTextContent('Loading recommendations');

    release();
    await findRows(3);
  });

  it('shows the error copy with Retry and refetches on click', async () => {
    let calls = 0;
    server.use(
      http.get('*/api/recommendations/rows', () => {
        calls += 1;
        if (calls === 1) {
          return HttpResponse.json(problemDetails(500), { status: 500 });
        }
        return HttpResponse.json(rowsBody(3));
      }),
    );
    renderPage();

    const retry = await screen.findByRole('button', { name: 'Retry' });
    expect(screen.getByRole('alert')).toHaveTextContent('Could not load recommendations.');

    fireEvent.click(retry);
    await findRows(3);
    expect(calls).toBe(2);
  });

  it('shows the no-seed empty copy with the library link and no Explore link', async () => {
    stubRows(0, false);
    renderPage();

    expect(
      await screen.findByText(
        'No recommendations yet. Mark movies as watched or liked to get some.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Browse the library' })).toHaveAttribute('href', '/');
    expect(screen.queryByRole('link', { name: 'Explore' })).not.toBeInTheDocument();
  });

  it('shows the seeded empty copy with the library link and no Explore link', async () => {
    stubRows(0, true);
    renderPage();

    expect(
      await screen.findByText(
        'No recommendations closely match the movies you have liked, watched, or added to your watchlist yet.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Browse the library' })).toHaveAttribute('href', '/');
    expect(screen.queryByRole('link', { name: 'Explore' })).not.toBeInTheDocument();
  });

  it('renders rows under Strict Mode with one request per mount settle', async () => {
    const requests = stubRows(3);
    render(
      <StrictMode>
        <QueryClientProvider client={makeQueryClient()}>
          <ForYouPage />
        </QueryClientProvider>
      </StrictMode>,
    );

    await findRows(3);
    expect(requests.length).toBeGreaterThanOrEqual(1);
  });
});
