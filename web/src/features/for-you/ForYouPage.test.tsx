import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { readFileSync } from 'node:fs';
import { http, HttpResponse } from 'msw';
import { dirname, join } from 'node:path';
import { StrictMode } from 'react';
import { fileURLToPath } from 'node:url';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { components } from '../../api/types';
import { problemDetails } from '../../mocks/fixtures';
import { server } from '../../test/server';
import { __resetMovieFeedbackStore } from '../../library/movieFeedbackStore';
import { __resetWatchlistStore } from '../../library/watchlistStore';
import { toUrlQuery } from '../library/filterQuery';
import ForYouPage, { type ForYouPageProps } from './ForYouPage';
import {
  INITIAL_ROW_COUNT,
  REVEAL_STEP,
  SCROLL_THROTTLE_MS,
  SENTINEL_MARGIN_PX,
  SENTINEL_ROOT_MARGIN,
} from './forYouReveal';

const here = dirname(fileURLToPath(import.meta.url));
const carouselCss = readFileSync(join(here, '../../ui/MovieCarousel.css'), 'utf8');

type MovieSummary = components['schemas']['MovieSummaryResponse'];
type RowsEnvelope = components['schemas']['RecommendationRowsDto'];
type RecommendationRow = components['schemas']['RecommendationRowDto'];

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

function makeRow(
  overrides: Partial<RecommendationRow> & Pick<RecommendationRow, 'key' | 'kind'>,
): RecommendationRow {
  const movieId = Number(overrides.key.replaceAll(/\D/g, '')) || 1;
  return {
    rewatch: false,
    subject: null,
    seeAll: null,
    ...overrides,
    items: overrides.items ?? [{ movie: makeMovie(movieId), evidence: null }],
  };
}

function stubRowsBody(body: RowsEnvelope) {
  const requests: string[] = [];
  server.use(
    http.get('*/api/recommendations/rows', ({ request }) => {
      requests.push(request.url);
      return HttpResponse.json(body);
    }),
  );
  return requests;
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

function installCarouselLayout(initial: { scrollWidth: number; clientWidth: number }) {
  const layout = { ...initial, scrollLeft: 0 };
  const saved = [
    Object.getOwnPropertyDescriptor(Element.prototype, 'scrollWidth'),
    Object.getOwnPropertyDescriptor(Element.prototype, 'clientWidth'),
    Object.getOwnPropertyDescriptor(Element.prototype, 'scrollLeft'),
    Object.getOwnPropertyDescriptor(Element.prototype, 'scrollBy'),
  ];
  Object.defineProperties(Element.prototype, {
    scrollWidth: { configurable: true, get: () => layout.scrollWidth },
    clientWidth: { configurable: true, get: () => layout.clientWidth },
    scrollLeft: {
      configurable: true,
      get: () => layout.scrollLeft,
      set: (value: number) => {
        layout.scrollLeft = value;
      },
    },
    scrollBy: {
      configurable: true,
      value(this: Element, options: ScrollToOptions = {}) {
        const delta = options.left ?? 0;
        const maxScroll = Math.max(0, layout.scrollWidth - layout.clientWidth);
        layout.scrollLeft = Math.min(Math.max(0, layout.scrollLeft + delta), maxScroll);
        this.dispatchEvent(new Event('scroll'));
      },
    },
  });
  return () => {
    const keys = ['scrollWidth', 'clientWidth', 'scrollLeft', 'scrollBy'] as const;
    keys.forEach((key, index) => {
      const descriptor = saved[index];
      if (descriptor) {
        Object.defineProperty(Element.prototype, key, descriptor);
      } else {
        Reflect.deleteProperty(Element.prototype, key);
      }
    });
  };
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

  it('renders each row heading from formatRowTitle and names its region by the h2', async () => {
    stubRowsBody({
      hasSeeds: true,
      rows: [
        makeRow({ key: 'row-1', kind: 'series' }),
        makeRow({ key: 'row-2', kind: 'becauseYouLiked', subject: { id: 7, name: 'Alien' } }),
        makeRow({ key: 'row-3', kind: 'decadeLoved', subject: { id: 1980, name: 'Eighties' } }),
        makeRow({ key: 'row-4', kind: 'genreToWatch', subject: { id: 2, name: 'Comedy' } }),
      ],
    });
    renderPage();
    await findRows(4);

    expect(screen.getByRole('heading', { level: 2, name: 'Next in a series' })).toBeInTheDocument();
    expect(
      screen.getByRole('heading', { level: 2, name: 'Because you liked Alien' }),
    ).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 2, name: '1980s favourites' })).toBeInTheDocument();
    expect(
      screen.getByRole('heading', { level: 2, name: 'Comedies to watch' }),
    ).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Because you liked Alien' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: '1980s favourites' })).toBeInTheDocument();
  });

  it('renders a long subject name in the row heading untruncated', async () => {
    const longName = 'A Very Long Indeed Director Name That Keeps Going And Going';
    stubRowsBody({
      hasSeeds: true,
      rows: [makeRow({ key: 'row-1', kind: 'director', subject: { id: 21, name: longName } })],
    });
    renderPage();
    await findRows(1);

    const heading = screen.getByRole('heading', { level: 2, name: `More from ${longName}` });
    expect(heading).toHaveTextContent(`More from ${longName}`);
    expect(heading.textContent).not.toContain('…');
  });

  it('shows the Rewatch pill only in rewatch rows', async () => {
    stubRowsBody({
      hasSeeds: true,
      rows: [
        makeRow({ key: 'row-1', kind: 'recent', rewatch: true }),
        makeRow({ key: 'row-2', kind: 'recent', rewatch: false }),
      ],
    });
    renderPage();
    await findRows(2);

    const pills = screen.getAllByText('Rewatch');
    expect(pills).toHaveLength(1);
    expect(
      within(screen.getAllByRole('region', { name: 'Recently added' })[0]).getByText('Rewatch'),
    ).toBeInTheDocument();
    expect(
      within(screen.getAllByRole('region', { name: 'Recently added' })[1]).queryByText('Rewatch'),
    ).not.toBeInTheDocument();
  });

  it('renders See all with count and Library helper href only when seeAll is non-null', async () => {
    const seeAll = {
      genreIds: [2],
      actorIds: [5],
      directorId: 9,
      sort: 'Added' as const,
      direction: 'Descending' as const,
      count: 7,
    };
    stubRowsBody({
      hasSeeds: true,
      rows: [
        makeRow({ key: 'row-1', kind: 'genreToWatch', subject: { id: 2, name: 'Comedy' }, seeAll }),
        makeRow({ key: 'row-2', kind: 'recent', seeAll: null }),
      ],
    });
    renderPage();
    await findRows(2);

    const link = screen.getByRole('link', { name: 'See all 7 →' });
    const filterFields = {
      genreIds: seeAll.genreIds,
      actorIds: seeAll.actorIds,
      directorId: seeAll.directorId,
      sort: seeAll.sort,
      direction: seeAll.direction,
    };
    expect(link).toHaveAttribute('href', `/?${toUrlQuery(filterFields)}`);
    expect(screen.getAllByRole('link', { name: /See all/ })).toHaveLength(1);
  });

  it('composes each row as one named region around a row-mode carousel at library card size', async () => {
    stubRowsBody({
      hasSeeds: true,
      rows: [makeRow({ key: 'row-1', kind: 'series' })],
    });
    const { container } = renderPage();
    await findRows(1);

    const rowElement = container.querySelector('[data-row-key="row-1"]');
    expect(rowElement).not.toBeNull();
    const row = within(rowElement as HTMLElement);
    expect(screen.getAllByRole('region', { name: 'Next in a series' })).toEqual([rowElement]);
    expect(row.queryAllByRole('region')).toHaveLength(0);
    expect(rowElement).toHaveAccessibleName('Next in a series');
    expect(row.getByRole('group')).toBeInTheDocument();
    expect(container.querySelector('.movie-carousel--row .movie-carousel-item')).not.toBeNull();
    expect(carouselCss).toContain('.movie-carousel--row .movie-carousel-item');
    expect(carouselCss).toContain('width: var(--library-grid-min)');
  });

  it('pages a row with arrow keys and focuses the first newly visible card', async () => {
    const restoreLayout = installCarouselLayout({ scrollWidth: 1200, clientWidth: 400 });
    try {
      stubRowsBody({
        hasSeeds: true,
        rows: [
          makeRow({
            key: 'row-1',
            kind: 'series',
            items: [1, 2, 3, 4, 5, 6].map((id) => ({ movie: makeMovie(id), evidence: null })),
          }),
        ],
      });
      renderPage();
      await findRows(1);
      const viewport = screen.getByRole('group', { name: 'Next in a series' });
      viewport.focus();
      fireEvent.keyDown(viewport, { key: 'ArrowRight' });
      const thirdPlayButton = screen.getByRole('button', { name: 'Play Movie 3' });
      expect(thirdPlayButton).toHaveFocus();
      fireEvent.keyDown(thirdPlayButton, { key: 'ArrowLeft' });
      expect(screen.getByRole('button', { name: 'Play Movie 1' })).toHaveFocus();
    } finally {
      restoreLayout();
    }
  });
});
