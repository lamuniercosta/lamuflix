import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { HttpResponse } from 'msw';
import { createOpenApiHttp } from 'openapi-msw';
import type { ComponentType, ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { components, paths } from './api/types';
import App from './App';
import type { MovieDetailsViewProps } from './features/movie-details/MovieDetailsView';
import type {
  EnrichmentConnectionFactory,
  EnrichmentHubConnection,
  EnrichmentStatusSubscription,
} from './library/useEnrichmentStatus';
import { useEnrichmentStatus } from './library/useEnrichmentStatus';
import { retryAcceptedHandler, standingBrowseQuery } from './test/handlers';
import { server } from './test/server';
import { installMediaStubs } from './test/mediaElement';
import { playerRegionLabel, playLabel } from './features/playback/playerCopy';

const recordedDetailsProps = vi.hoisted(() => [] as MovieDetailsViewProps[]);

vi.mock('./features/movie-details/MovieDetailsView', async (importOriginal) => {
  const actual = await importOriginal<{ default: ComponentType<MovieDetailsViewProps> }>();
  function RecordingMovieDetailsView(props: MovieDetailsViewProps) {
    recordedDetailsProps.push(props);
    return <actual.default {...props} />;
  }
  return { default: RecordingMovieDetailsView };
});

const http = createOpenApiHttp<paths>({ baseUrl: '*' });

interface ShellFakeConnection extends EnrichmentHubConnection {
  startCalls: number;
  stopCalls: number;
}

function createShellFakeHub() {
  const connections: ShellFakeConnection[] = [];
  const factory: EnrichmentConnectionFactory = () => {
    const connection: ShellFakeConnection = {
      startCalls: 0,
      stopCalls: 0,
      start: async () => {
        connection.startCalls += 1;
      },
      stop: async () => {
        connection.stopCalls += 1;
      },
      on: () => {},
      off: () => {},
      onreconnected: () => {},
      onclose: () => {},
    };
    connections.push(connection);
    return connection;
  };
  return { factory, connections };
}

function ShellHarness({ factory }: { factory: EnrichmentConnectionFactory }) {
  const enrichmentStatus = useEnrichmentStatus(factory);
  return <App enrichmentStatus={enrichmentStatus} />;
}

function renderShell(factory: EnrichmentConnectionFactory) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  function Wrapper({ children }: { children: ReactNode }) {
    return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
  }
  return render(<ShellHarness factory={factory} />, { wrapper: Wrapper });
}

function renderApp(enrichmentStatus?: EnrichmentStatusSubscription) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  function Wrapper({ children }: { children: ReactNode }) {
    return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
  }
  return render(<App enrichmentStatus={enrichmentStatus} />, { wrapper: Wrapper });
}

function detailsBackLink() {
  const link = screen
    .getAllByRole('link', { name: 'Library' })
    .find((element) => !element.closest('nav'));
  if (!link) throw new Error('Details back link not found');
  return link;
}

type VersionDto = components['schemas']['VersionDto'];

function versionSuccess(payload: VersionDto) {
  return http.get('/api/version', () => HttpResponse.json(payload, { status: 200 }));
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

function versionPattern() {
  return /^(?:dev|v0\.1\.0(?:[-+][\w.]+)?) \((?:unknown|[0-9a-f]{8})\)$/;
}

afterEach(() => {
  window.history.replaceState({}, '', '/');
  recordedDetailsProps.length = 0;
  cleanup();
});

describe('App library host', () => {
  it('shows the Bulk import button, a Pending badge without an Enriched badge, and a polite live region', async () => {
    renderApp();

    expect(screen.getByRole('button', { name: 'Bulk import' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Import folder' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(await screen.findByText('Dune')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Arrival' })).toBeInTheDocument();
    expect(
      within(screen.getByRole('list', { name: 'Movies' })).queryByText('Enriched'),
    ).not.toBeInTheDocument();
    expect(
      within(screen.getByRole('list', { name: 'Movies' })).getByText('Pending'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Retry / })).not.toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Movies' })).toHaveAttribute('aria-live', 'polite');
    expect(document.activeElement).not.toBe(screen.getByRole('list', { name: 'Movies' }));
  });

  it('shows Retry only for NotFound and Failed rows with row-specific names', async () => {
    server.use(
      http.get('/api/movies', () =>
        HttpResponse.json(
          {
            items: [
              {
                id: 1,
                title: 'Dune',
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
              },
              {
                id: 2,
                title: 'Arrival',
                posterUrl: null,
                releaseYear: null,
                runtime: null,
                imdbRating: null,
                enrichmentStatus: 'Pending',
                isInWatchlist: false,
                isWatched: false,
                isNotInterested: false,
                review: 'none',
                failureCategory: null,
                failureMessage: null,
              },
              {
                id: 3,
                title: 'Lost Film',
                posterUrl: null,
                releaseYear: null,
                runtime: null,
                imdbRating: null,
                enrichmentStatus: 'NotFound',
                isInWatchlist: false,
                isWatched: false,
                isNotInterested: false,
                review: 'none',
                failureCategory: null,
                failureMessage: null,
              },
              {
                id: 4,
                title: 'Broken Cut',
                posterUrl: null,
                releaseYear: null,
                runtime: null,
                imdbRating: null,
                enrichmentStatus: 'Failed',
                isInWatchlist: false,
                isWatched: false,
                isNotInterested: false,
                review: 'none',
                failureCategory: null,
                failureMessage: null,
              },
            ],
            totalCount: 4,
          },
          { status: 200 },
        ),
      ),
    );

    renderApp();

    expect(await screen.findByRole('heading', { name: 'Lost Film' })).toBeInTheDocument();
    expect(
      within(screen.getByRole('list', { name: 'Movies' })).getByText('Not found'),
    ).toBeInTheDocument();
    expect(
      within(screen.getByRole('list', { name: 'Movies' })).getByText('Failed'),
    ).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Retry Lost Film' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Retry Broken Cut' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Retry Dune' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Retry Arrival' })).not.toBeInTheDocument();
  });

  it('shows the empty-library copy when browse returns no items', async () => {
    server.use(
      http.get('/api/movies', () =>
        HttpResponse.json({ items: [], totalCount: 0 }, { status: 200 }),
      ),
    );

    renderApp();

    expect(
      await screen.findByText('No movies yet. Bulk import the library to get started.'),
    ).toBeInTheDocument();
  });

  it('sends the A6 standing first-page browse query', async () => {
    let search = '';
    server.use(
      http.get('/api/movies', ({ request }) => {
        search = new URL(request.url).search;
        return HttpResponse.json({ items: [], totalCount: 0 }, { status: 200 });
      }),
    );

    renderApp();

    expect(
      await screen.findByText('No movies yet. Bulk import the library to get started.'),
    ).toBeInTheDocument();
    expect(search).toBe(
      `?sort=${standingBrowseQuery.sort}&direction=${standingBrowseQuery.direction}&page=${standingBrowseQuery.page}&pageSize=${standingBrowseQuery.pageSize}`,
    );
  });

  it(
    'opens the bulk import dialog with candidates, actions, and focus trap',
    { timeout: 15000 },
    async () => {
      server.use(
        http.get('/api/movies/import/candidates', () =>
          HttpResponse.json({ newFolders: ['Alpha'] }, { status: 200 }),
        ),
      );
      renderApp();
      const bulkImport = screen.getByRole('button', { name: 'Bulk import' });
      fireEvent.click(bulkImport);

      const dialog = screen.getByRole('dialog', { name: 'Bulk import' });
      expect(dialog).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Import' })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
      expect(
        await within(dialog).findByLabelText('Alpha', {}, { timeout: 10_000 }),
      ).toBeInTheDocument();
      fireEvent.click(screen.getByLabelText('Alpha'));

      within(dialog).getByRole('button', { name: 'Clear all' }).focus();
      fireEvent.keyDown(dialog, { key: 'Tab', shiftKey: true });
      expect(within(dialog).getByRole('button', { name: 'Import' })).toHaveFocus();
      fireEvent.keyDown(dialog, { key: 'Tab' });
      expect(within(dialog).getByRole('button', { name: 'Clear all' })).toHaveFocus();
    },
  );

  it('returns focus to Bulk import on Escape and Cancel', async () => {
    renderApp();
    const bulkImport = screen.getByRole('button', { name: 'Bulk import' });

    fireEvent.click(bulkImport);
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(bulkImport).toHaveFocus();

    fireEvent.click(bulkImport);
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(bulkImport).toHaveFocus();
  });
});

describe('App movie details routing', () => {
  it('mounts MovieDetailsView with the parsed id on /movies/<id>', async () => {
    window.history.replaceState({}, '', '/movies/1');

    renderApp();

    expect(await screen.findByRole('heading', { name: 'Dune' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();
  });

  it('renders the library screen on paths outside /movies/<id>', async () => {
    window.history.replaceState({}, '', '/archive');

    renderApp();

    expect(screen.getByRole('button', { name: 'Bulk import' })).toBeInTheDocument();
    expect(await screen.findByText('Dune')).toBeInTheDocument();
  });
});

describe('App layout shell', () => {
  it('shares the wordmark, navigation, import action, and search on library and watchlist', async () => {
    window.history.replaceState({}, '', '/');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    expect(screen.getByRole('link', { name: 'LamuFlix' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Library' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Watchlist' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Bulk import' })).toBeInTheDocument();
    expect(screen.getByPlaceholderText('Search titles')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Watchlist' }));
    expect(new URLSearchParams(window.location.search).get('watchlist')).toBe('true');
    expect(screen.getByRole('button', { name: 'Watchlist' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    expect(screen.getByRole('link', { name: 'LamuFlix' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Bulk import' })).toBeInTheDocument();
  });

  it('places Explore immediately after For You, marks it current on /explore, and hides shell search there', async () => {
    window.history.replaceState({}, '', '/');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    const nav = screen.getByRole('navigation', { name: 'Primary' });
    const navLabels = Array.from(nav.children).map((child) => child.textContent?.trim());
    const forYouIndex = navLabels.indexOf('For You');
    expect(forYouIndex).toBeGreaterThanOrEqual(0);
    expect(navLabels[forYouIndex + 1]).toBe('Explore');

    const exploreLink = screen.getByRole('link', { name: 'Explore' });
    expect(exploreLink).toHaveAttribute('href', '/explore');

    fireEvent.click(exploreLink);

    expect(window.location.pathname).toBe('/explore');
    expect(await screen.findByRole('region', { name: 'Explore picks' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Explore' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('link', { name: 'For You' })).not.toHaveAttribute('aria-current');
    expect(screen.queryByPlaceholderText('Search titles')).not.toBeInTheDocument();
  });

  it('reflects a shared ?watchlist=true link in the shell toggle', async () => {
    window.history.replaceState({}, '', '/?watchlist=true');
    renderApp();
    await screen.findByText('Your watchlist is empty.');

    expect(screen.getByRole('button', { name: 'Watchlist' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
  });

  it('falls back to the library for malformed, non-positive, and non-integer detail paths', async () => {
    for (const path of ['/movies/abc', '/movies/0', '/movies/-4', '/movies/1.5']) {
      window.history.replaceState({}, '', path);
      const view = renderApp();
      expect(await screen.findByText('Dune', {}, { timeout: 10_000 })).toBeInTheDocument();
      expect(screen.queryByRole('button', { name: playLabel('Dune') })).not.toBeInTheDocument();
      view.unmount();
      cleanup();
      window.history.replaceState({}, '', '/');
    }
  });

  it('opens a movie client-side through the shared notification without a synthetic popstate', async () => {
    window.history.replaceState({}, '', '/?statuses=Pending');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });
    const dispatch = vi.spyOn(window, 'dispatchEvent');

    fireEvent.click(screen.getByRole('link', { name: 'Dune' }));
    expect(await screen.findByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();

    const popstateEvents = dispatch.mock.calls.filter(([event]) => event instanceof PopStateEvent);
    expect(popstateEvents).toHaveLength(0);
    expect(window.location.pathname).toBe('/movies/1');
    expect(window.history.state).toEqual({ libraryReturnUrl: '/?statuses=Pending' });
    expect(screen.getAllByRole('heading', { name: 'Dune' })).toHaveLength(1);

    dispatch.mockRestore();
  });

  it('opens a movie client-side and restores the exact originating query from the back link', async () => {
    window.history.replaceState({}, '', '/?statuses=Pending&sort=Title&direction=Ascending');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    fireEvent.click(screen.getByRole('link', { name: 'Dune' }));
    expect(await screen.findByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/movies/1');

    fireEvent.click(screen.getByRole('link', { name: 'Library (Pending)' }));
    expect(window.location.pathname).toBe('/');
    expect(window.location.search).toBe('?statuses=Pending&sort=Title&direction=Ascending');
    expect(await screen.findByRole('link', { name: 'Dune' })).toBeInTheDocument();
  });

  it('sends a direct detail route back link to the default library without valid return state', async () => {
    window.history.replaceState(null, '', '/movies/1');
    renderApp();
    expect(await screen.findByRole('heading', { name: 'Dune' })).toBeInTheDocument();

    fireEvent.click(detailsBackLink());
    expect(window.location.pathname).toBe('/');
    expect(await screen.findByRole('link', { name: 'Dune' })).toBeInTheDocument();
  });

  it('rejects untrusted return state and falls back to the default library', async () => {
    window.history.replaceState(
      { libraryReturnUrl: 'https://example.com/?text=x' },
      '',
      '/movies/1',
    );
    renderApp();
    expect(await screen.findByRole('heading', { name: 'Dune' })).toBeInTheDocument();

    fireEvent.click(detailsBackLink());
    expect(window.location.pathname).toBe('/');
    expect(window.location.search).toBe('');
  });

  it('updates the mounted route on browser Back and Forward', async () => {
    window.history.replaceState({}, '', '/');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    fireEvent.click(screen.getByRole('link', { name: 'Dune' }));
    expect(await screen.findByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();

    window.history.replaceState({}, '', '/');
    window.dispatchEvent(new PopStateEvent('popstate'));
    expect(await screen.findByRole('link', { name: 'Dune' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: playLabel('Dune') })).not.toBeInTheDocument();
  });

  it('keeps details search local until Enter, then preserves filters and replaces text', async () => {
    window.history.replaceState({}, '', '/?statuses=Pending');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    fireEvent.click(screen.getByRole('link', { name: 'Dune' }));
    expect(await screen.findByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();

    const search = screen.getByPlaceholderText('Search titles');
    fireEvent.change(search, { target: { value: 'arrival' } });
    expect(window.location.pathname).toBe('/movies/1');

    const form = search.closest('form');
    expect(form).not.toBeNull();
    fireEvent.submit(form!);
    await waitFor(() => {
      expect(window.location.pathname).toBe('/');
    });
    const params = new URLSearchParams(window.location.search);
    expect(params.get('text')).toBe('arrival');
    expect(params.getAll('statuses')).toContain('Pending');
    expect(params.get('page') ?? '1').toBe('1');
  });

  it('cancels a pending shell search when browser history changes route', async () => {
    window.history.replaceState({}, '', '/');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    fireEvent.change(screen.getByPlaceholderText('Search titles'), {
      target: { value: 'dune' },
    });
    window.history.replaceState({}, '', '/?statuses=Pending');
    window.dispatchEvent(new PopStateEvent('popstate'));

    await new Promise((resolve) => setTimeout(resolve, 600));
    const params = new URLSearchParams(window.location.search);
    expect(params.get('text')).toBeNull();
    expect(params.getAll('statuses')).toContain('Pending');
  });

  it('shows the library Clear button only while the search has text', async () => {
    window.history.replaceState({}, '', '/');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    expect(screen.queryByRole('button', { name: 'Clear search' })).not.toBeInTheDocument();
    fireEvent.change(screen.getByPlaceholderText('Search titles'), {
      target: { value: 'dune' },
    });
    expect(screen.getByRole('button', { name: 'Clear search' })).toBeInTheDocument();
  });

  it('clears the library search at once, keeps focus, and drops the text param', async () => {
    window.history.replaceState({}, '', '/?text=dune');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    fireEvent.click(screen.getByRole('button', { name: 'Clear search' }));
    const search = screen.getByPlaceholderText('Search titles');
    expect(search).toHaveValue('');
    expect(search).toHaveFocus();
    await waitFor(() => {
      expect(new URLSearchParams(window.location.search).get('text')).toBeNull();
    });
  });

  it('clears details search text in place without leaving the details page', async () => {
    window.history.replaceState({}, '', '/');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    fireEvent.click(screen.getByRole('link', { name: 'Dune' }));
    expect(await screen.findByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();

    const search = screen.getByPlaceholderText('Search titles');
    fireEvent.change(search, { target: { value: 'arrival' } });
    fireEvent.click(screen.getByRole('button', { name: 'Clear search' }));
    expect(search).toHaveValue('');
    expect(search).toHaveFocus();
    expect(window.location.pathname).toBe('/movies/1');
  });

  it('resyncs the details back link when only history state changes', async () => {
    window.history.replaceState({ libraryReturnUrl: '/?text=a' }, '', '/movies/1');
    renderApp();
    expect(await screen.findByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Library ("a")' })).toHaveAttribute('href', '/?text=a');

    window.history.replaceState({ libraryReturnUrl: '/?text=b' }, '', '/movies/1');
    window.dispatchEvent(new PopStateEvent('popstate'));
    await waitFor(() => {
      expect(screen.getByRole('link', { name: 'Library ("b")' })).toHaveAttribute(
        'href',
        '/?text=b',
      );
    });
  });

  it('toggles a card bookmark optimistically from the shared shell', async () => {
    server.use(
      http.post('/api/movies/{id}/watchlist', () => new HttpResponse(null, { status: 204 })),
    );
    window.history.replaceState({}, '', '/');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    fireEvent.click(screen.getAllByRole('button', { name: /^Add to Watchlist, / })[0]);
    await waitFor(() => {
      expect(
        screen.getAllByRole('button', { name: /^Remove from Watchlist, / })[0],
      ).toBeInTheDocument();
    });
  });

  it(
    'retries enrichment from the shared shell and marks the row Pending',
    { timeout: 15000 },
    async () => {
      let calls = 0;
      server.use(
        http.get('/api/movies', () => {
          calls += 1;
          return HttpResponse.json(
            {
              items: [
                {
                  id: 3,
                  title: 'Lost Film',
                  posterUrl: null,
                  releaseYear: null,
                  runtime: null,
                  imdbRating: null,
                  enrichmentStatus: calls > 1 ? 'Pending' : 'NotFound',
                  isInWatchlist: false,
                  isWatched: false,
                  isNotInterested: false,
                  review: 'none',
                  failureCategory: null,
                  failureMessage: null,
                },
              ],
              totalCount: 1,
            },
            { status: 200 },
          );
        }),
        retryAcceptedHandler,
      );
      window.history.replaceState({}, '', '/');
      renderApp();
      await screen.findByRole('heading', { name: 'Lost Film' }, { timeout: 10_000 });

      fireEvent.click(screen.getByRole('button', { name: 'Retry Lost Film' }));
      await waitFor(
        () => {
          expect(screen.queryByRole('button', { name: 'Retry Lost Film' })).not.toBeInTheDocument();
        },
        { timeout: 10_000 },
      );
    },
  );

  it('opens the in-page player from a card Play without posting the launch contract', async () => {
    const posts: string[] = [];
    server.use(
      http.post('/api/movies/{id}/play', ({ request }) => {
        posts.push(request.url);
        return new HttpResponse(null, { status: 204 });
      }),
    );
    const media = installMediaStubs();
    try {
      window.history.replaceState({}, '', '/?statuses=Pending');
      renderApp();
      await screen.findByText('Dune', {}, { timeout: 10_000 });

      fireEvent.click(screen.getByRole('button', { name: 'Play Dune' }));

      expect(await screen.findByRole('heading', { name: 'Dune' })).toBeInTheDocument();
      expect(window.location.pathname).toBe('/movies/1');
      expect(window.history.state).toEqual({
        libraryReturnUrl: '/?statuses=Pending',
        playerIntent: true,
      });
      const region = await screen.findByRole('region', { name: playerRegionLabel('Dune') });
      expect(region).toBeInTheDocument();
      await waitFor(() => expect(media.calls).toContain('play'));
      await new Promise((resolve) => setTimeout(resolve, 30));
      expect(posts).toEqual([]);
    } finally {
      media.restore();
    }
  });

  it('debounces shell search without discarding other active filters', async () => {
    window.history.replaceState({}, '', '/?statuses=Pending');
    renderApp();
    await screen.findByText('Dune', {}, { timeout: 10_000 });

    fireEvent.change(screen.getByPlaceholderText('Search titles'), {
      target: { value: 'dune' },
    });
    await waitFor(
      () => {
        const params = new URLSearchParams(window.location.search);
        expect(params.get('text')).toBe('dune');
      },
      { timeout: 10_000 },
    );
    expect(new URLSearchParams(window.location.search).getAll('statuses')).toContain('Pending');
  });
});

describe('App version line', () => {
  const fullSha = '8a2deb9b4c5d6e7f8091a2b3c4d5e6f708192a3b';

  it('shows a tagged release with an eight-character commit in the shell footer', async () => {
    server.use(versionSuccess({ release: 'v0.1.0', commit: fullSha }));

    renderApp();

    expect(await screen.findByText('v0.1.0 (8a2deb9b)')).toBeInTheDocument();
    expect(screen.queryByText('dev (8a2deb9b)')).not.toBeInTheDocument();
  });

  it('shows dev with an eight-character commit when release is null', async () => {
    server.use(versionSuccess({ release: null, commit: fullSha }));

    renderApp();

    expect(await screen.findByText('dev (8a2deb9b)')).toBeInTheDocument();
    expect(screen.queryByText(fullSha)).not.toBeInTheDocument();
  });

  it('renders unknown verbatim when release is null and commit is unknown', async () => {
    server.use(versionSuccess({ release: null, commit: 'unknown' }));

    renderApp();

    expect(await screen.findByText('dev (unknown)')).toBeInTheDocument();
  });

  it('omits the line while the version request is held, then shows the settled line', async () => {
    const hold = deferred<Response>();
    server.use(http.get('/api/version', () => hold.promise));

    renderApp();
    expect(await screen.findByText('Dune', {}, { timeout: 10_000 })).toBeInTheDocument();
    expect(screen.queryByText(versionPattern())).not.toBeInTheDocument();
    expect(document.body.textContent).not.toContain('unknown)');

    hold.resolve(
      HttpResponse.json({ release: null, commit: fullSha } satisfies VersionDto, { status: 200 }),
    );

    expect(await screen.findByText('dev (8a2deb9b)')).toBeInTheDocument();
  });

  it('omits the line and any placeholder after a controlled failed response', async () => {
    const hold = deferred<Response>();
    server.use(http.get('/api/version', () => hold.promise));

    renderApp();
    expect(await screen.findByText('Dune', {}, { timeout: 10_000 })).toBeInTheDocument();
    expect(screen.queryByText(versionPattern())).not.toBeInTheDocument();

    hold.resolve(new HttpResponse(null, { status: 500 }));

    await waitFor(() => expect(screen.queryByText(versionPattern())).not.toBeInTheDocument());
    expect(document.body.textContent).not.toContain('unknown)');
  });

  it('hides the cached line when a background refetch fails after a success', async () => {
    server.use(versionSuccess({ release: null, commit: fullSha }));

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    function Wrapper({ children }: { children: ReactNode }) {
      return <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>;
    }
    render(<App />, { wrapper: Wrapper });

    expect(await screen.findByText('dev (8a2deb9b)')).toBeInTheDocument();

    const hold = deferred<Response>();
    server.use(http.get('/api/version', () => hold.promise));
    act(() => {
      void queryClient.invalidateQueries({ queryKey: ['version'] });
    });

    await waitFor(() => expect(screen.queryByText(versionPattern())).not.toBeInTheDocument());

    hold.resolve(new HttpResponse(null, { status: 500 }));

    await waitFor(() => {
      const state = queryClient.getQueryState(['version']);
      expect(state?.fetchStatus).toBe('idle');
      expect(state?.status).toBe('error');
    });
    expect(screen.queryByText(versionPattern())).not.toBeInTheDocument();
    expect(document.body.textContent).not.toContain('unknown)');
  });

  it('shows exactly one version line in the shell footer when no status page is present', async () => {
    server.use(versionSuccess({ release: null, commit: fullSha }));

    renderApp();

    const lines = await screen.findAllByText('dev (8a2deb9b)');
    expect(lines).toHaveLength(1);
    expect(lines[0].closest('footer')).not.toBeNull();
  });
});

describe('App enrichment hub shell', () => {
  it('keeps one session connection while navigating between Library and Details', async () => {
    window.history.replaceState({}, '', '/');
    const { factory, connections } = createShellFakeHub();

    renderShell(factory);

    await screen.findByText('Dune', {}, { timeout: 10_000 });
    expect(connections).toHaveLength(1);
    expect(connections[0].startCalls).toBe(1);

    fireEvent.click(screen.getByRole('link', { name: 'Dune' }));
    expect(await screen.findByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();

    fireEvent.click(detailsBackLink());
    expect(await screen.findByText('Dune')).toBeInTheDocument();

    expect(connections).toHaveLength(1);
    expect(connections[0].startCalls).toBe(1);
    expect(connections[0].stopCalls).toBe(0);
  });

  it('forwards the subscription seam to the mounted details view', async () => {
    window.history.replaceState({}, '', '/movies/1');
    const seam: EnrichmentStatusSubscription = { subscribe: () => () => {} };

    renderApp(seam);

    expect(await screen.findByRole('button', { name: playLabel('Dune') })).toBeInTheDocument();
    expect(recordedDetailsProps.at(-1)?.enrichmentStatus).toBe(seam);
  });
});
