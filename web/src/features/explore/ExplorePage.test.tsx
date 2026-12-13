import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { server } from '../../test/server';
import { __resetMovieFeedbackStore } from '../../library/movieFeedbackStore';
import { __resetWatchlistStore } from '../../library/watchlistStore';
import ExplorePage from './ExplorePage';
import type { OutsideLibraryCard, OutsideLibraryResponse } from './outsideLibraryApi';

function cards(count: number, startId = 945961): OutsideLibraryCard[] {
  return Array.from({ length: count }, (_, index) => ({
    tmdbId: startId + index,
    title: `Pick ${startId + index}`,
    releaseYear: 1995,
    posterPath: '/outside-library.jpg',
    reason: 'Recommended for Heat and Collateral',
    seeds: [],
  }));
}

const FACETS: OutsideLibraryResponse['facets'] = {
  seeds: [
    { key: 'movie:945961', title: 'Heat', count: 3 },
    { key: 'tmdb:603', title: 'The Matrix', count: 2 },
  ],
  decades: [
    { decade: 1990, count: 5 },
    { decade: 2000, count: 4 },
  ],
};

function pagedResponse(
  items: OutsideLibraryCard[],
  page: number,
  totalCount: number,
): OutsideLibraryResponse {
  return {
    items,
    page,
    pageSize: 20,
    totalCount,
    facets: FACETS,
  };
}

function pageByRequest(request: Request): OutsideLibraryResponse {
  const url = new URL(request.url);
  const page = Number(url.searchParams.get('page') ?? '1');
  const totalCount = 45;
  const startId = 945961 + (page - 1) * 20;
  const count = Math.max(0, Math.min(20, totalCount - (page - 1) * 20));
  return pagedResponse(cards(count, startId), page, totalCount);
}

function renderWithQuery(children: ReactNode) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{children}</QueryClientProvider>);
}

describe('ExplorePage', () => {
  beforeEach(() => {
    __resetMovieFeedbackStore();
    __resetWatchlistStore();
  });

  afterEach(() => {
    window.history.replaceState({}, '', '/explore');
  });

  it('reads the toolbar count from totalCount and paginates at 20 per page', async () => {
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        const page = Number(new URL(request.url).searchParams.get('page') ?? '1');
        return HttpResponse.json(
          page === 2 ? pagedResponse(cards(5, 945981), 2, 25) : pagedResponse(cards(20), 1, 25),
        );
      }),
    );

    renderWithQuery(<ExplorePage />);

    const region = await screen.findByRole('region', { name: 'Explore picks' });
    expect(within(region).getByRole('heading', { level: 2, name: 'Explore picks' })).toBeVisible();
    expect(within(region).getByText('25 picks from TMDB')).toBeInTheDocument();
    expect(within(region).getByText('Showing 1–20 of 25')).toBeInTheDocument();
    expect(within(region).getAllByRole('listitem')).toHaveLength(20);
    expect(within(region).getByRole('button', { name: 'Previous' })).toBeDisabled();
    expect(within(region).getByRole('button', { name: 'Next' })).toBeEnabled();

    fireEvent.click(within(region).getByRole('button', { name: 'Next' }));

    await waitFor(() =>
      expect(within(region).getByText('Showing 21–25 of 25')).toBeInTheDocument(),
    );
    expect(within(region).getAllByRole('listitem')).toHaveLength(5);
    expect(within(region).getByRole('button', { name: 'Previous' })).toBeEnabled();
  });

  it('shows the no-picks empty state when nothing exists at all', async () => {
    server.use(
      http.get('*/api/recommendations/not-in-library', () =>
        HttpResponse.json(pagedResponse([], 1, 0)),
      ),
    );

    renderWithQuery(<ExplorePage />);

    const region = await screen.findByRole('region', { name: 'Explore picks' });
    expect(
      within(region).getByText(
        'No picks yet — like or watch more films in your library, then check back.',
      ),
    ).toBeVisible();
    expect(within(region).getByText('0 picks from TMDB')).toBeInTheDocument();
    expect(within(region).getByText('Showing 0–0 of 0')).toBeInTheDocument();
    expect(within(region).queryByRole('listitem')).not.toBeInTheDocument();
  });

  it('shows the filtered empty state when a seed is selected', async () => {
    const requests: string[] = [];
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        requests.push(request.url);
        return HttpResponse.json(pagedResponse([], 1, 0));
      }),
    );

    renderWithQuery(<ExplorePage initialQuery={{ seeds: ['movie:945961'] }} />);

    const region = await screen.findByRole('region', { name: 'Explore picks' });
    expect(
      within(region).getByText('No picks match these filters — clear a filter to see more.'),
    ).toBeVisible();
    await waitFor(() => expect(requests.length).toBeGreaterThan(0));
    expect(new URL(requests[0]).searchParams.getAll('seed')).toEqual(['movie:945961']);
  });

  it('sends each sort and resets the page to 1 on a sort or filter change', async () => {
    const requests: URL[] = [];
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        requests.push(new URL(request.url));
        return HttpResponse.json(pageByRequest(request));
      }),
    );

    renderWithQuery(<ExplorePage />);

    const region = await screen.findByRole('region', { name: 'Explore picks' });
    const sort = within(region).getByRole('combobox', { name: /Sort by/ });
    expect(sort).toHaveValue('match');

    fireEvent.change(sort, { target: { value: 'title' } });
    await waitFor(() =>
      expect(requests.some((url) => url.searchParams.get('sort') === 'title')).toBe(true),
    );
    expect(sort).toHaveValue('title');
    expect(new URLSearchParams(window.location.search).get('sort')).toBe('title');

    fireEvent.click(within(region).getByRole('button', { name: 'Next' }));
    await waitFor(() =>
      expect(within(region).getByText('Showing 21–40 of 45')).toBeInTheDocument(),
    );

    fireEvent.change(sort, { target: { value: 'year' } });
    await waitFor(() =>
      expect(
        requests.some(
          (url) => url.searchParams.get('sort') === 'year' && url.searchParams.get('page') === '1',
        ),
      ).toBe(true),
    );
    await waitFor(() => expect(within(region).getByText('Showing 1–20 of 45')).toBeInTheDocument());
    expect(new URLSearchParams(window.location.search).get('page')).toBeNull();

    fireEvent.click(within(region).getByRole('button', { name: 'Next' }));
    await waitFor(() =>
      expect(within(region).getByText('Showing 21–40 of 45')).toBeInTheDocument(),
    );
    fireEvent.click(within(region).getByRole('button', { name: /^Filters/ }));
    fireEvent.click(within(region).getByRole('checkbox', { name: /Heat/ }));
    await waitFor(() =>
      expect(
        requests.some(
          (url) =>
            url.searchParams.get('page') === '1' &&
            url.searchParams.getAll('seed').includes('movie:945961'),
        ),
      ).toBe(true),
    );
    await waitFor(() => expect(within(region).getByText('Showing 1–20 of 45')).toBeInTheDocument());
  });

  it('restores page, sort, seeds and decades from the URL on load', async () => {
    const requests: URL[] = [];
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        requests.push(new URL(request.url));
        return HttpResponse.json(pageByRequest(request));
      }),
    );
    window.history.replaceState(
      {},
      '',
      '/explore?page=2&sort=year&seed=movie:945961&seed=tmdb:603&decade=1990',
    );

    renderWithQuery(<ExplorePage />);

    const region = await screen.findByRole('region', { name: 'Explore picks' });
    await waitFor(() => expect(requests.length).toBeGreaterThan(0));
    const first = requests[0];
    expect(first.searchParams.get('page')).toBe('2');
    expect(first.searchParams.get('sort')).toBe('year');
    expect(first.searchParams.getAll('seed')).toEqual(['movie:945961', 'tmdb:603']);
    expect(first.searchParams.getAll('decade')).toEqual(['1990']);
    expect(within(region).getByRole('combobox', { name: /Sort by/ })).toHaveValue('year');
    expect(await within(region).findByText('Showing 21–40 of 45')).toBeInTheDocument();

    fireEvent.click(within(region).getByRole('button', { name: /^Filters/ }));
    expect(within(region).getByRole('checkbox', { name: /Heat/ })).toBeChecked();
    expect(within(region).getByRole('checkbox', { name: /The Matrix/ })).toBeChecked();
    expect(within(region).getByRole('checkbox', { name: /1990s/ })).toBeChecked();
  });

  it('moves the page parameter with Next and Previous', async () => {
    const requests: URL[] = [];
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        requests.push(new URL(request.url));
        return HttpResponse.json(pageByRequest(request));
      }),
    );
    window.history.replaceState({}, '', '/explore?page=2');

    renderWithQuery(<ExplorePage />);

    const region = await screen.findByRole('region', { name: 'Explore picks' });
    expect(await within(region).findByText('Showing 21–40 of 45')).toBeInTheDocument();

    fireEvent.click(within(region).getByRole('button', { name: 'Next' }));
    await waitFor(() =>
      expect(within(region).getByText('Showing 41–45 of 45')).toBeInTheDocument(),
    );
    expect(new URLSearchParams(window.location.search).get('page')).toBe('3');
    expect(requests.at(-1)?.searchParams.get('page')).toBe('3');

    fireEvent.click(within(region).getByRole('button', { name: 'Previous' }));
    await waitFor(() =>
      expect(within(region).getByText('Showing 21–40 of 45')).toBeInTheDocument(),
    );
    expect(new URLSearchParams(window.location.search).get('page')).toBe('2');
  });

  it('falls back to page 1, match sort and no filters for an invalid URL', async () => {
    const requests: URL[] = [];
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) => {
        requests.push(new URL(request.url));
        return HttpResponse.json(pageByRequest(request));
      }),
    );
    window.history.replaceState({}, '', '/explore?page=0&sort=bogus&seed=bad&decade=1991');

    renderWithQuery(<ExplorePage />);

    const region = await screen.findByRole('region', { name: 'Explore picks' });
    await waitFor(() => expect(requests.length).toBeGreaterThan(0));
    const first = requests[0];
    expect(first.searchParams.get('page')).toBe('1');
    expect(first.searchParams.get('sort')).toBe('match');
    expect(first.searchParams.getAll('seed')).toEqual([]);
    expect(first.searchParams.getAll('decade')).toEqual([]);
    expect(within(region).getByRole('combobox', { name: /Sort by/ })).toHaveValue('match');
    expect(await within(region).findByText('Showing 1–20 of 45')).toBeInTheDocument();
  });

  it('toggles Grid and List locally, defaulting to Grid, without writing the choice to the URL', async () => {
    server.use(
      http.get('*/api/recommendations/not-in-library', ({ request }) =>
        HttpResponse.json(pageByRequest(request)),
      ),
    );

    renderWithQuery(<ExplorePage />);

    const region = await screen.findByRole('region', { name: 'Explore picks' });
    expect(await within(region).findByText('Showing 1–20 of 45')).toBeInTheDocument();
    expect(within(region).getByRole('button', { name: 'Grid' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    expect(region.querySelectorAll('.outside-library-card')).toHaveLength(20);
    expect(region.querySelectorAll('.movie-row')).toHaveLength(0);

    fireEvent.click(within(region).getByRole('button', { name: 'List' }));

    expect(within(region).getByRole('button', { name: 'List' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    const rows = region.querySelectorAll('.movie-row');
    expect(rows).toHaveLength(20);
    expect(region.querySelectorAll('.outside-library-card')).toHaveLength(0);
    const firstRow = rows[0];
    expect(within(firstRow as HTMLElement).getByRole('heading', { level: 3 }).textContent).toBe(
      'Pick 945961',
    );
    expect(within(firstRow as HTMLElement).getByText('1995')).toBeInTheDocument();
    expect(
      within(firstRow as HTMLElement).getByText('Recommended for Heat and Collateral'),
    ).toBeInTheDocument();
    expect(within(firstRow as HTMLElement).getByRole('img')).toHaveAttribute(
      'src',
      'https://image.tmdb.org/t/p/w500/outside-library.jpg',
    );
    expect(
      within(firstRow as HTMLElement).getByRole('link', {
        name: 'View Pick 945961 on TMDB (opens in a new tab)',
      }),
    ).toBeInTheDocument();
    expect(
      within(firstRow as HTMLElement)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['👍 Liked it', '✓ Watched it', '✕ Not interested']);
    expect(window.location.search).not.toContain('variant');
    expect(window.location.search).not.toContain('list');

    fireEvent.click(within(region).getByRole('button', { name: 'Grid' }));
    expect(within(region).getByRole('button', { name: 'Grid' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    expect(region.querySelectorAll('.outside-library-card')).toHaveLength(20);
  });
});
