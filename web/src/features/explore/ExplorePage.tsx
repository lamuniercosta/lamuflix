import { useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react';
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
  recordOutsideLibraryChoice,
  removeOutsideLibraryChoice,
  useOutsideLibraryRecommendations,
  type OutsideLibraryCard,
  type OutsideLibraryChoice,
  type OutsideLibraryResponse,
} from './outsideLibraryApi';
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

const NOTICE_DURATION_MS = 10_000;
const SAVE_ERROR = 'Choice was not saved';
const UNDO_FAILURE = 'Undo failed';
const EMPTY_WITHOUT_FILTERS =
  'No picks yet \u2014 like or watch more films in your library, then check back.';
const EMPTY_WITH_FILTERS = 'No picks match these filters \u2014 clear a filter to see more.';

type Notice = {
  operationId: number;
  title: string;
  choice: OutsideLibraryChoice;
};

type ChoiceOperation = {
  sequence: number;
  tmdbId: number;
  card: OutsideLibraryCard;
  index: number;
  order: number[];
  putSettled: Promise<'saved' | 'failed'>;
  resolvePut: (result: 'saved' | 'failed') => void;
  undoRequested: boolean;
  deleteSettled: boolean;
};

type RestoredCard = {
  card: OutsideLibraryCard;
  index: number;
  order: number[];
  sequence: number;
};

function deferredResult<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

function withoutKey<T>(source: Record<number, T>, key: number): Record<number, T> {
  const next = { ...source };
  delete next[key];
  return next;
}

function withoutOwner(source: Record<number, number>, sequence: number): Record<number, number> {
  const next = { ...source };
  for (const id of Object.keys(next).map(Number)) {
    if (next[id] === sequence) {
      delete next[id];
    }
  }
  return next;
}

function noticeText(title: string, choice: OutsideLibraryChoice): string {
  if (choice === 'liked') {
    return `Marked ${title} as liked · Undo`;
  }
  if (choice === 'watched') {
    return `Marked ${title} as watched · Undo`;
  }
  return `Hidden ${title} · Undo`;
}

function idOf(card: OutsideLibraryCard): number {
  return Number(card.tmdbId);
}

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
  const [excluded, setExcluded] = useState<Record<number, number>>({});
  const [restored, setRestored] = useState<Record<number, RestoredCard>>({});
  const [cardErrors, setCardErrors] = useState<
    Record<number, { sequence: number; message: string }>
  >({});
  const [notice, setNotice] = useState<Notice | null>(null);
  const [announcement, setAnnouncement] = useState('');
  const operations = useRef(new Map<number, ChoiceOperation>());
  const queues = useRef(new Map<number, Promise<void>>());
  const serverIds = useRef<Set<number> | null>(null);
  const latestData = useRef<OutsideLibraryCard[] | null>(null);
  const refillOwners = useRef<Record<number, number>>({});
  const activeNotice = useRef<number | null>(null);
  const sequence = useRef(0);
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
      if (keyChanged) {
        operations.current.clear();
        serverIds.current = null;
        refillOwners.current = {};
        activeNotice.current = null;
        setExcluded({});
        setRestored({});
        setCardErrors({});
        setNotice(null);
        setAnnouncement('');
      }
      servedKey.current = dataKey;
      servedRef.current = servedResponse;
      setServed(servedResponse);
    }
    latestData.current = data.items;

    const incoming = new Set(data.items.map(idOf));
    if (serverIds.current === null) {
      serverIds.current = incoming;
      return;
    }

    const added = [...incoming].filter((id) => !serverIds.current?.has(id));
    serverIds.current = incoming;
    if (added.length === 0) {
      return;
    }

    const owner = [...operations.current.values()]
      .filter((operation) => operation.undoRequested)
      .sort((left, right) => right.sequence - left.sequence)[0];
    if (owner === undefined) {
      return;
    }

    if ([...operations.current.values()].some((candidate) => candidate.sequence > owner.sequence)) {
      owner.undoRequested = false;
      refillOwners.current = withoutOwner(refillOwners.current, owner.sequence);
      setExcluded((current) => withoutOwner(current, owner.sequence));
      return;
    }

    if (owner.deleteSettled) {
      setExcluded((current) => {
        const next = { ...current };
        for (const id of added) {
          if (id !== owner.tmdbId) {
            next[id] = owner.sequence;
          }
        }
        return next;
      });
      return;
    }

    const next = { ...refillOwners.current };
    for (const id of added) {
      if (id !== owner.tmdbId) {
        next[id] = owner.sequence;
      }
    }
    refillOwners.current = next;
  }, [data, paramsForPage, queryClient]);

  useEffect(() => {
    if (notice === null) {
      return;
    }
    const operationId = notice.operationId;
    const timer = setTimeout(() => {
      if (activeNotice.current === operationId) {
        activeNotice.current = null;
        setNotice((current) => (current?.operationId === operationId ? null : current));
      }
    }, NOTICE_DURATION_MS);
    return () => clearTimeout(timer);
  }, [notice]);

  const cards = useMemo(() => {
    const source = served?.items ?? [];
    const blocked = new Set(Object.keys(excluded).map(Number));
    for (const id of Object.keys(restored).map(Number)) {
      blocked.add(id);
    }
    const visible = source.filter((card) => !blocked.has(idOf(card)));
    const insertions = Object.values(restored).sort((left, right) => left.index - right.index);
    const order = insertions[0]?.order;
    if (order !== undefined) {
      const rank = new Map(order.map((id, position) => [id, position]));
      visible.sort(
        (left, right) =>
          (rank.get(idOf(left)) ?? Number.MAX_SAFE_INTEGER) -
          (rank.get(idOf(right)) ?? Number.MAX_SAFE_INTEGER),
      );
    }
    for (const insertion of insertions) {
      if (!excluded[idOf(insertion.card)]) {
        visible.splice(Math.min(insertion.index, visible.length), 0, insertion.card);
      }
    }
    return visible;
  }, [served, excluded, restored]);

  function enqueue(tmdbId: number, task: () => Promise<void>): Promise<void> {
    const previous = queues.current.get(tmdbId) ?? Promise.resolve();
    const next = previous.catch(() => undefined).then(task);
    queues.current.set(tmdbId, next);
    return next;
  }

  function handleChoice(card: OutsideLibraryCard, choice: OutsideLibraryChoice) {
    const operationId = ++sequence.current;
    const put = deferredResult<'saved' | 'failed'>();
    const tmdbId = idOf(card);
    const index = cards.findIndex((candidate) => idOf(candidate) === tmdbId);
    const operation: ChoiceOperation = {
      sequence: operationId,
      tmdbId,
      card,
      index: index < 0 ? 0 : index,
      order: cards.map(idOf),
      putSettled: put.promise,
      resolvePut: put.resolve,
      undoRequested: false,
      deleteSettled: false,
    };
    operations.current.set(tmdbId, operation);

    setExcluded((current) => ({ ...current, [tmdbId]: operationId }));
    setRestored((current) => withoutKey(current, tmdbId));
    setCardErrors((current) => withoutKey(current, tmdbId));
    setAnnouncement('');
    activeNotice.current = operationId;
    setNotice({ operationId, title: card.title, choice });

    void enqueue(tmdbId, async () => {
      try {
        await recordOutsideLibraryChoice(tmdbId, choice);
        put.resolve('saved');
        if (operations.current.get(tmdbId)?.sequence !== operationId) {
          return;
        }
        await refetchCurrentPage();
      } catch {
        put.resolve('failed');
        setCardErrors((current) =>
          current[tmdbId]?.sequence > operationId
            ? current
            : { ...current, [tmdbId]: { sequence: operationId, message: SAVE_ERROR } },
        );
        setExcluded((current) =>
          current[tmdbId] === operationId ? withoutKey(current, tmdbId) : current,
        );
        setNotice((current) => {
          if (current?.operationId !== operationId) {
            return current;
          }
          if (activeNotice.current === operationId) {
            activeNotice.current = null;
          }
          return null;
        });
      }
    });
  }

  function handleUndo() {
    const current = notice;
    if (current === null || activeNotice.current !== current.operationId) {
      return;
    }
    const operation = [...operations.current.values()].find(
      (candidate) => candidate.sequence === current.operationId,
    );
    if (operation === undefined || operation.sequence !== current.operationId) {
      return;
    }

    activeNotice.current = null;
    setNotice(null);
    operation.undoRequested = true;
    setExcluded((state) => withoutKey(state, operation.tmdbId));
    setRestored((state) => ({
      ...state,
      [operation.tmdbId]: {
        card: operation.card,
        index: operation.index,
        order: operation.order,
        sequence: operation.sequence,
      },
    }));

    void enqueue(operation.tmdbId, async () => {
      const outcome = await operation.putSettled;
      if (
        outcome !== 'saved' ||
        operations.current.get(operation.tmdbId)?.sequence !== operation.sequence
      ) {
        return;
      }

      try {
        await removeOutsideLibraryChoice(operation.tmdbId);
        operation.deleteSettled = true;
        const superseded = [...operations.current.values()].some(
          (candidate) => candidate.sequence > operation.sequence,
        );
        if (superseded) {
          await refetchCurrentPage();
          return;
        }
        const originalIds = new Set(operation.order);
        const observed = (latestData.current ?? [])
          .map(idOf)
          .filter((id) => id !== operation.tmdbId && !originalIds.has(id));
        const tracked = Object.entries(refillOwners.current)
          .filter(([, owner]) => owner === operation.sequence)
          .map(([id]) => Number(id));
        const refills = [...new Set([...observed, ...tracked])];
        if (refills.length > 0) {
          setExcluded((state) => {
            const next = { ...state };
            for (const id of refills) {
              next[id] = operation.sequence;
            }
            return next;
          });
        }
        await refetchCurrentPage();
      } catch {
        if (operations.current.get(operation.tmdbId)?.sequence !== operation.sequence) {
          return;
        }
        setRestored((state) => withoutKey(state, operation.tmdbId));
        setExcluded((state) => ({ ...state, [operation.tmdbId]: operation.sequence }));
        setAnnouncement(UNDO_FAILURE);
      }
    });
  }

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
          <span className="outside-library-notice-text">
            {noticeText(notice.title, notice.choice)}
          </span>
          <button type="button" className="outside-library-undo" onClick={handleUndo}>
            Undo
          </button>
        </div>
      )}
      <p className="sr-only" role="status" aria-live="polite">
        {announcement}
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
                  error={cardErrors[idOf(card)]?.message}
                  onChoice={handleChoice}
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
                  error={cardErrors[idOf(card)]?.message}
                  onChoice={handleChoice}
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
