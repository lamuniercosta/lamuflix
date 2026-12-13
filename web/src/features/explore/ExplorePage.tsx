import { useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useId, useRef, useState } from 'react';
import { subscribeToRouteChange } from '../app-navigation/appNavigation';
import LibraryResultsToolbar, { type LibrarySortOption } from '../../library/LibraryResultsToolbar';
import type { LibraryVariant } from '../../library/LibraryTile';
import Pagination from '../../library/Pagination';
import TmdbAttribution, { TMDB_TERMS_URL } from '../../ui/TmdbAttribution';
import ExploreCard from './ExploreCard';
import ExploreFilterRail from './ExploreFilterRail';
import {
  fetchOutsideLibraryRecommendations,
  outsideLibraryQueryKey,
  useOutsideLibraryRecommendations,
  type OutsideLibraryResponse,
} from './outsideLibraryApi';
import useExploreChoices from './useExploreChoices';
import {
  normalizeExploreQuery,
  parseExploreQuery,
  serializeExploreQuery,
  toggleExploreDecade,
  toggleExploreSeed,
  withExplorePage,
  withExploreSort,
  type ExploreQueryState,
} from './exploreQuery';
import '../../library/browse.css';
import '../../library/library.css';
import './ExplorePage.css';

const EXPLORE_SORT_OPTIONS: readonly LibrarySortOption[] = [
  { label: 'Best match', value: 'match' },
  { label: 'Title (A-Z)', value: 'title' },
  { label: 'Year (newest)', value: 'year' },
];

function replaceExploreQuery(next: ExploreQueryState): void {
  try {
    const search = serializeExploreQuery(next);
    const path = window.location.pathname || '/explore';
    window.history.replaceState(null, '', search ? `${path}?${search}` : path);
  } catch {
    /* history is unavailable in this environment */
  }
}

export const EXPLORE_HEADING = 'Explore picks';
export { TMDB_TERMS_URL };

const EMPTY_WITHOUT_FILTERS =
  'No picks yet \u2014 like or watch more films in your library, then check back.';
const EMPTY_WITH_FILTERS = 'No picks match these filters \u2014 clear a filter to see more.';

type ServedPage = Omit<OutsideLibraryResponse, 'page'> & { page: number };

function normalizeServedResponse(response: OutsideLibraryResponse): ServedPage {
  return { ...response, page: Number(response.page) };
}

export interface ExplorePageProps {
  initialQuery?: Partial<ExploreQueryState>;
}

export default function ExplorePage({ initialQuery }: ExplorePageProps) {
  const headingId = useId();
  const panelId = useId();
  const toggleRef = useRef<HTMLButtonElement>(null);
  const queryClient = useQueryClient();
  const urlDriven = initialQuery === undefined;
  const [query, setQuery] = useState<ExploreQueryState>(() =>
    initialQuery !== undefined
      ? normalizeExploreQuery(initialQuery)
      : parseExploreQuery(window.location.search),
  );
  const queryRef = useRef(query);
  const [variant, setVariant] = useState<LibraryVariant>('grid');
  const [panelOpen, setPanelOpen] = useState(
    () =>
      typeof window.matchMedia === 'function' && window.matchMedia('(min-width: 64rem)').matches,
  );
  const paramsForPage = useCallback(
    (page: number) => ({
      page,
      pageSize: query.pageSize,
      sort: query.sort,
      seeds: query.seeds,
      decades: query.decades,
    }),
    [query],
  );
  const { data, isPending, isError } = useOutsideLibraryRecommendations(paramsForPage(query.page));
  const [served, setServed] = useState<ServedPage | null>(null);
  const generation = useRef(0);
  const servedRef = useRef<ServedPage | null>(null);
  const servedKey = useRef<string | null>(null);

  function applyQuery(nextRaw: ExploreQueryState) {
    const next = normalizeExploreQuery(nextRaw);
    const changed =
      JSON.stringify(outsideLibraryQueryKey(queryRef.current)) !==
      JSON.stringify(outsideLibraryQueryKey(next));
    queryRef.current = next;
    setQuery(next);
    if (changed) {
      generation.current = 0;
    }
    replaceExploreQuery(next);
  }

  useEffect(() => {
    if (!urlDriven) {
      return;
    }
    return subscribeToRouteChange(() => applyQuery(parseExploreQuery(window.location.search)));
  }, [urlDriven]);

  async function fetchPage(page: number): Promise<OutsideLibraryResponse> {
    return queryClient.fetchQuery({
      queryKey: outsideLibraryQueryKey(paramsForPage(page)),
      queryFn: ({ signal }) =>
        fetchOutsideLibraryRecommendations({ ...paramsForPage(page), signal }),
      staleTime: 0,
    });
  }

  function commitServed(response: OutsideLibraryResponse, expectedGeneration: number) {
    const servedResponse = normalizeServedResponse(response);
    queryClient.setQueryData(
      outsideLibraryQueryKey(paramsForPage(servedResponse.page)),
      servedResponse,
    );
    if (expectedGeneration !== generation.current) {
      return;
    }
    servedKey.current = JSON.stringify(outsideLibraryQueryKey(paramsForPage(servedResponse.page)));
    servedRef.current = servedResponse;
    setServed(servedResponse);
  }

  async function refetchCurrentPage() {
    const page = servedRef.current?.page ?? queryRef.current.page;
    const expectedGeneration = ++generation.current;
    try {
      const response = await fetchPage(page);
      commitServed(response, expectedGeneration);
      const servedPage = Number(response.page);
      if (servedPage !== page) {
        applyQuery(withExplorePage(queryRef.current, servedPage));
      }
    } catch {
      // Keep the served cards and summary until the viewer chooses again.
    }
  }

  function handlePageChange(page: number) {
    applyQuery(withExplorePage(queryRef.current, page));
  }

  const choices = useExploreChoices({
    sourceCards: served?.items ?? [],
    incomingCards: data?.items,
    resetKey:
      data === undefined
        ? null
        : JSON.stringify(outsideLibraryQueryKey(paramsForPage(Number(data.page)))),
    refetchCurrentPage,
  });
  const cards = choices.cards;
  const notice = choices.notice;

  useEffect(() => {
    if (data === undefined) {
      return;
    }
    const servedResponse = normalizeServedResponse(data);
    const dataKey = JSON.stringify(outsideLibraryQueryKey(paramsForPage(servedResponse.page)));
    const keyChanged = servedKey.current !== null && servedKey.current !== dataKey;
    queryClient.setQueryData(
      outsideLibraryQueryKey(paramsForPage(servedResponse.page)),
      servedResponse,
    );
    if (generation.current === 0 || keyChanged) {
      servedKey.current = dataKey;
      servedRef.current = servedResponse;
      setServed(servedResponse);
    }
  }, [data, paramsForPage, queryClient]);

  if (served === null || (isPending && cards.length === 0) || (isError && cards.length === 0)) {
    return null;
  }

  const hasActiveFilters = query.seeds.length > 0 || query.decades.length > 0;
  const isEmpty = cards.length === 0 && served.items.length === 0;

  return (
    <section className="outside-library-section" role="region" aria-labelledby={headingId}>
      <div className="outside-library-header">
        <h2 id={headingId} className="outside-library-heading">
          {EXPLORE_HEADING}
        </h2>
        <div className="outside-library-controls">
          <div className="outside-library-credit">
            <TmdbAttribution />
          </div>
        </div>
      </div>
      {notice === null ? null : (
        <div className="outside-library-notice" role="status" aria-live="polite">
          <span className="outside-library-notice-text">{notice.text}</span>
          <button type="button" className="outside-library-undo" onClick={choices.handleUndo}>
            Undo
          </button>
        </div>
      )}
      <p className="sr-only" role="status" aria-live="polite">
        {choices.announcement}
      </p>
      <div className="library-body" data-rail={panelOpen ? 'open' : 'closed'}>
        <aside
          id={panelId}
          className="filter-collapse"
          data-open={String(panelOpen)}
          inert={!panelOpen}
        >
          <ExploreFilterRail
            facets={served.facets}
            selectedSeeds={query.seeds}
            selectedDecades={query.decades}
            onToggleSeed={(key) => applyQuery(toggleExploreSeed(queryRef.current, key))}
            onToggleDecade={(decade) => applyQuery(toggleExploreDecade(queryRef.current, decade))}
          />
        </aside>
        <div className="library-main">
          <LibraryResultsToolbar
            toggleRef={toggleRef}
            panelOpen={panelOpen}
            panelId={panelId}
            groupCount={(query.seeds.length > 0 ? 1 : 0) + (query.decades.length > 0 ? 1 : 0)}
            countText={`${Number(served.totalCount)} picks from TMDB`}
            sort={query.sort}
            direction=""
            variant={variant}
            sortOptions={EXPLORE_SORT_OPTIONS}
            onTogglePanel={() => setPanelOpen((open) => !open)}
            onSortChange={(value) => applyQuery(withExploreSort(queryRef.current, value))}
            onVariantChange={setVariant}
          />
          {isEmpty ? (
            <p>{hasActiveFilters ? EMPTY_WITH_FILTERS : EMPTY_WITHOUT_FILTERS}</p>
          ) : cards.length === 0 ? null : variant === 'grid' ? (
            <ul className="outside-library-cards">
              {cards.map((card) => (
                <ExploreCard
                  key={card.tmdbId}
                  card={card}
                  error={choices.errorForCard(Number(card.tmdbId))}
                  onChoice={choices.handleChoice}
                />
              ))}
            </ul>
          ) : (
            <ul className="explore-rows">
              {cards.map((card) => (
                <ExploreCard
                  key={card.tmdbId}
                  variant="list"
                  card={card}
                  error={choices.errorForCard(Number(card.tmdbId))}
                  onChoice={choices.handleChoice}
                />
              ))}
            </ul>
          )}
        </div>
      </div>
      <Pagination
        page={served.page}
        pageSize={Number(served.pageSize)}
        totalCount={Number(served.totalCount)}
        setPage={(page) => void handlePageChange(page)}
      />
    </section>
  );
}
