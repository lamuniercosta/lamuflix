import { useQuery } from '@tanstack/react-query';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { client } from './api/client';
import {
  currentReturnUrl,
  libraryReturnSearch,
  openMovie,
  parseMovieId,
  readReturnUrl,
  subscribeToRouteChange,
  useAppNavigation,
} from './features/app-navigation/useAppNavigation';
import { EXPLORE_ROUTE, isExploreRoute } from './features/app-navigation/appNavigation';
import {
  DEBOUNCE_MS,
  DEFAULT_PAGE,
  parseFilterQuery,
  toUrlQuery,
} from './features/library/filterQuery';
import type { FilterQuery } from './features/library/filterQuery';
import { useDebouncedSearch } from './features/library/useDebouncedSearch';
import DetailsBackLink from './features/movie-details/DetailsBackLink';
import MovieDetailsView from './features/movie-details/MovieDetailsView';
import ForYouPage from './features/for-you/ForYouPage';
import ExplorePage from './features/explore/ExplorePage';
import BulkImportDialog from './library/BulkImportDialog';
import LibraryErrorBoundary from './library/LibraryErrorBoundary';
import LibraryView from './library/LibraryView';
import StatusPage from './status/StatusPage';
import type { components } from './api/types';
import type { EnrichmentStatusSubscription } from './library/useEnrichmentStatus';
import { AmbientProvider } from './ui/AmbientProvider';
import { CloseIcon, RetryIcon, SearchIcon } from './ui/icons';
import TmdbAttribution from './ui/TmdbAttribution';

function shellSearchId(prefix: string): string {
  return `${prefix}-shell-search`;
}

type VersionDto = components['schemas']['VersionDto'];

function formatVersionLine(version: VersionDto): string {
  const release = version.release ?? 'dev';
  const shortCommit = version.commit === 'unknown' ? version.commit : version.commit.slice(0, 8);
  return `${release} (${shortCommit})`;
}

function VersionLine() {
  const { data, isError, isFetching } = useQuery({
    queryKey: ['version'],
    queryFn: async () => {
      const { data: version, error } = await client.GET('/api/version');
      if (error !== undefined || version === undefined) {
        throw new Error('Version request did not return a body');
      }
      return version;
    },
    retry: false,
    refetchOnWindowFocus: false,
  });

  if (data === undefined || isError || isFetching) {
    return null;
  }

  return (
    <span className="lamu-version-line" style={{ opacity: 0.7 }}>
      {formatVersionLine(data)}
    </span>
  );
}

function SearchField({
  id,
  value,
  onChange,
  onClear,
}: {
  id: string;
  value: string;
  onChange: (value: string) => void;
  onClear?: () => void;
}) {
  const inputRef = useRef<HTMLInputElement>(null);
  return (
    <div className="lamu-search-field">
      <SearchIcon size={20} />
      <label className="sr-only" htmlFor={id}>
        Search titles
      </label>
      <input
        ref={inputRef}
        id={id}
        type="search"
        placeholder="Search titles"
        value={value}
        onChange={(event) => onChange(event.target.value)}
      />
      {onClear !== undefined && value !== '' ? (
        <button
          type="button"
          className="lamu-search-field-clear"
          aria-label="Clear search"
          onClick={() => {
            onClear();
            inputRef.current?.focus();
          }}
        >
          <CloseIcon size={16} />
        </button>
      ) : null}
    </div>
  );
}

function ShellSearch({
  id,
  initialText,
  routeKey,
  onCommittedText,
}: {
  id: string;
  initialText: string;
  routeKey: number;
  onCommittedText: (text: string) => void;
}) {
  const [draft, setDraft] = useState(initialText);
  const [prevText, setPrevText] = useState(initialText);
  const [prevKey, setPrevKey] = useState(routeKey);
  if (initialText !== prevText || routeKey !== prevKey) {
    setPrevText(initialText);
    setPrevKey(routeKey);
    setDraft(initialText);
  }
  const target = useMemo(() => onCommittedText, [onCommittedText]);
  const commit = useDebouncedSearch(
    useCallback((value: string) => target(value), [target]),
    DEBOUNCE_MS,
  );
  const commitRef = useRef(commit);
  useEffect(() => {
    commitRef.current = commit;
  });
  const prevRouteKeyRef = useRef(routeKey);
  useEffect(() => {
    if (prevRouteKeyRef.current !== routeKey) {
      prevRouteKeyRef.current = routeKey;
      commitRef.current.cancel();
    }
  });
  useEffect(() => {
    return subscribeToRouteChange(() => {
      commitRef.current.cancel();
    });
  }, []);

  return (
    <div className="lamu-shell-search">
      <SearchField
        id={id}
        value={draft}
        onChange={(value) => {
          setDraft(value);
          commit.schedule(value);
        }}
        onClear={() => {
          commit.cancel();
          setDraft('');
          target('');
        }}
      />
    </div>
  );
}

function DetailsSearch({
  id,
  initialText,
  onSubmit,
}: {
  id: string;
  initialText: string;
  onSubmit: (text: string) => void;
}) {
  const [draft, setDraft] = useState(initialText);
  const [prev, setPrev] = useState(initialText);
  if (initialText !== prev) {
    setPrev(initialText);
    setDraft(initialText);
  }
  return (
    <div className="lamu-shell-search">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          onSubmit(draft);
        }}
      >
        <SearchField id={id} value={draft} onChange={setDraft} onClear={() => setDraft('')} />
      </form>
    </div>
  );
}

export interface AppProps {
  enrichmentStatus?: EnrichmentStatusSubscription;
}

export default function App({ enrichmentStatus }: AppProps) {
  const [importOpen, setImportOpen] = useState(false);
  const bulkImportButtonRef = useRef<HTMLButtonElement>(null);
  const { route, navigate } = useAppNavigation();

  const movieId = parseMovieId(route.pathname);
  const isDetails = movieId !== null;
  const isForYou = route.pathname === '/for-you';
  const isExplore = isExploreRoute(route.pathname);
  const isStatus = route.pathname === '/status';
  const libraryQuery = useMemo<FilterQuery>(() => parseFilterQuery(route.search), [route.search]);
  const watchlistActive = useMemo(
    () => new URLSearchParams(route.search).get('watchlist') === 'true',
    [route.search],
  );

  function closeImport() {
    setImportOpen(false);
    bulkImportButtonRef.current?.focus();
  }

  const applyLibraryQuery = useCallback(
    (next: FilterQuery, options?: { replace?: boolean }) => {
      const search = toUrlQuery(next);
      navigate(search ? `/?${search}` : '/', {
        replace: options?.replace ?? false,
      });
    },
    [navigate],
  );

  const handleShellSearchText = useCallback(
    (text: string) => {
      const next = parseFilterQuery(libraryQuery);
      next.text = text;
      next.page = DEFAULT_PAGE;
      applyLibraryQuery(next, { replace: true });
    },
    [libraryQuery, applyLibraryQuery],
  );

  const goLibrary = useCallback(
    (watchlist: boolean) => {
      const params = new URLSearchParams(route.pathname === '/' ? route.search : '');
      if (watchlist) {
        params.set('watchlist', 'true');
      } else {
        params.delete('watchlist');
      }
      if (params.has('page')) {
        params.set('page', '1');
      }
      const search = params.toString();
      navigate(search ? `/?${search}` : '/', {});
    },
    [route.pathname, route.search, navigate],
  );

  const detailsReturnTarget = isDetails ? (currentReturnUrl() ?? '/') : null;

  const handleDetailsBack = useCallback(
    (event: React.MouseEvent) => {
      event.preventDefault();
      navigate(detailsReturnTarget ?? '/', {});
    },
    [detailsReturnTarget, navigate],
  );

  const handleDetailsSearchSubmit = useCallback(
    (text: string) => {
      const base = libraryReturnSearch(readReturnUrl(window.history.state));
      const next = parseFilterQuery(base);
      next.text = text;
      next.page = DEFAULT_PAGE;
      const search = toUrlQuery(next);
      navigate(search ? `/?${search}` : '/', {});
    },
    [navigate],
  );

  const headerSearchId = useMemo(
    () => shellSearchId(isDetails ? 'details' : 'library'),
    [isDetails],
  );
  const detailsReturnSearch = isDetails
    ? libraryReturnSearch(readReturnUrl(window.history.state))
    : '';
  const detailsDraft = detailsReturnSearch ? parseFilterQuery(detailsReturnSearch).text : '';

  return (
    <AmbientProvider>
      <div className="lamu-app">
        <div className="lamu-shell">
          <div className="lamu-frame">
            <header className="lamu-shell-header">
              <a
                className="lamu-wordmark"
                href="/"
                onClick={(event) => {
                  event.preventDefault();
                  goLibrary(false);
                }}
              >
                LamuFlix
              </a>
              <nav className="lamu-shell-nav" aria-label="Primary">
                <a
                  className="lamu-nav-tab"
                  href="/"
                  aria-current={
                    isDetails || isForYou || isExplore || isStatus || watchlistActive
                      ? undefined
                      : 'page'
                  }
                  onClick={(event) => {
                    event.preventDefault();
                    goLibrary(false);
                  }}
                >
                  Library
                </a>
                <button
                  type="button"
                  className="lamu-nav-tab"
                  aria-pressed={isForYou || isExplore ? false : watchlistActive}
                  onClick={() => goLibrary(isForYou || isExplore ? true : !watchlistActive)}
                >
                  Watchlist
                </button>
                <a
                  className="lamu-nav-tab"
                  href="/for-you"
                  aria-current={isForYou ? 'page' : undefined}
                  onClick={(event) => {
                    event.preventDefault();
                    navigate('/for-you', {});
                  }}
                >
                  For You
                </a>
                <a
                  className="lamu-nav-tab"
                  href={EXPLORE_ROUTE}
                  aria-current={isExplore ? 'page' : undefined}
                  onClick={(event) => {
                    event.preventDefault();
                    navigate(EXPLORE_ROUTE, {});
                  }}
                >
                  Explore
                </a>
                <a
                  className="lamu-nav-tab"
                  href="/status"
                  aria-current={isStatus ? 'page' : undefined}
                  onClick={(event) => {
                    event.preventDefault();
                    navigate('/status', {});
                  }}
                >
                  Status
                </a>
                {isDetails ? (
                  <DetailsSearch
                    id={headerSearchId}
                    initialText={detailsDraft}
                    onSubmit={handleDetailsSearchSubmit}
                  />
                ) : null}
              </nav>
              <button
                ref={bulkImportButtonRef}
                type="button"
                className="lamu-pill-button"
                onClick={() => setImportOpen(true)}
              >
                <RetryIcon size={18} />
                Bulk import
              </button>
            </header>
            {!isDetails && !isForYou && !isExplore && !isStatus ? (
              <div className="lamu-query">
                <ShellSearch
                  id={headerSearchId}
                  initialText={libraryQuery.text}
                  routeKey={route.routeKey}
                  onCommittedText={handleShellSearchText}
                />
              </div>
            ) : null}
            {isDetails && movieId !== null ? (
              <main>
                <DetailsBackLink href={detailsReturnTarget ?? '/'} onClick={handleDetailsBack} />
                <MovieDetailsView movieId={movieId} enrichmentStatus={enrichmentStatus} />
              </main>
            ) : isForYou ? (
              <main>
                <ForYouPage onOpenMovie={openMovie} />
              </main>
            ) : isExplore ? (
              <main>
                <ExplorePage />
              </main>
            ) : isStatus ? (
              <main>
                <StatusPage />
              </main>
            ) : (
              <main>
                <LibraryErrorBoundary>
                  <LibraryView
                    inWatchlist={watchlistActive}
                    query={libraryQuery}
                    routeKey={route.routeKey}
                    routePath={route.pathname}
                    onQueryChange={applyLibraryQuery}
                    onOpenMovie={openMovie}
                  />
                </LibraryErrorBoundary>
              </main>
            )}
            <footer
              className="lamu-app-footer"
              style={{
                display: 'flex',
                flexWrap: 'wrap',
                alignItems: 'center',
                justifyContent: 'space-between',
                gap: 'var(--lamu-space-3)',
                padding: 'var(--lamu-space-6) var(--lamu-gutter) 0',
                fontSize: '0.75rem',
              }}
            >
              <TmdbAttribution />
              <VersionLine />
            </footer>
          </div>
        </div>
        <BulkImportDialog open={importOpen} onClose={closeImport} />
      </div>
    </AmbientProvider>
  );
}
