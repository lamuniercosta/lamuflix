import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it } from 'vitest';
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
    facets: { seeds: [], decades: [] },
  };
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
});
