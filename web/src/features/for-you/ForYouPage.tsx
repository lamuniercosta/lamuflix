import { useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useId, useRef, useState } from 'react';
import MovieCard from '../../library/MovieCard';
import '../../library/library.css';
import type { components } from '../../api/types';
import { MovieCarousel } from '../../ui/MovieCarousel';
import { toUrlQuery } from '../library/filterQuery';
import { forYouRowsQueryKey, useForYouRows, type ForYouRows } from './forYouApi';
import type { MovieFeedbackFlags } from '../../library/movieFeedbackStore';
import { formatRowTitle } from './forYouRowTitle';
import {
  INITIAL_ROW_COUNT,
  SCROLL_THROTTLE_MS,
  SENTINEL_ROOT_MARGIN,
  createRevealController,
  hasUnrevealedRows,
  isSentinelWithinRevealMargin,
  type RevealController,
} from './forYouReveal';
import './ForYouPage.css';

export interface ForYouPageProps {
  onOpenMovie?: (id: number | string) => void;
}

const INITIAL_ERROR = 'Could not load recommendations.';
const EMPTY_WITHOUT_SEEDS = 'No recommendations yet. Mark movies as watched or liked to get some.';
const EMPTY_WITH_SEEDS =
  'No recommendations closely match the movies you have liked, watched, or added to your watchlist yet.';
const BROWSE_LIBRARY_LABEL = 'Browse the library';
const LIBRARY_HREF = '/';
const EXPLORE_HREF = '/explore';
const EXPLORE_LABEL = 'Explore';
const END_MARKER_TEXT = "You've reached the end of your rows.";
const REWATCH_PILL_LABEL = 'Rewatch';

type RecommendationRow = components['schemas']['RecommendationRowDto'];
type RecommendationRows = ForYouRows;

const rowsQueryKey: readonly string[] = forYouRowsQueryKey;

function seeAllHref(row: RecommendationRow): string {
  if (!row.seeAll) {
    return LIBRARY_HREF;
  }
  const query = toUrlQuery({
    genreIds: row.seeAll.genreIds ?? [],
    actorIds: row.seeAll.actorIds ?? [],
    directorId: row.seeAll.directorId ?? null,
    sort: row.seeAll.sort,
    direction: row.seeAll.direction,
  });
  return query ? `/?${query}` : LIBRARY_HREF;
}

export default function ForYouPage({ onOpenMovie }: ForYouPageProps) {
  const pageHeadingId = useId();
  const queryClient = useQueryClient();
  const { data, isPending, isError, refetch } = useForYouRows();

  const patchOccurrence = useCallback(
    (rowKey: string, movieId: number | string, flags: MovieFeedbackFlags) => {
      const current = queryClient.getQueryData<RecommendationRows>(rowsQueryKey);
      const row = current?.rows.find((candidate) => candidate.key === rowKey);
      const occurrence = row?.items.find((item) => item.movie.id === movieId);
      if (!current || !row || !occurrence) {
        return;
      }
      queryClient.setQueryData<RecommendationRows>(rowsQueryKey, (old) =>
        old
          ? {
              ...old,
              rows: old.rows.map((candidate) =>
                candidate.key !== rowKey
                  ? candidate
                  : {
                      ...candidate,
                      items: candidate.items.map((item) =>
                        item.movie.id === movieId
                          ? {
                              ...item,
                              movie: {
                                ...item.movie,
                                isWatched: flags.isWatched,
                                review: flags.review,
                              },
                            }
                          : item,
                      ),
                    },
              ),
            }
          : old,
      );
    },
    [queryClient],
  );
  const [visibleCount, setVisibleCount] = useState(INITIAL_ROW_COUNT);

  const totalCount = data?.rows.length ?? 0;
  const effectiveVisibleCount = Math.min(visibleCount, totalCount);
  const unrevealedRemain = hasUnrevealedRows(visibleCount, totalCount);
  const exhausted = totalCount > 0 && !unrevealedRemain;
  const visibleRows = (data?.rows ?? []).slice(0, effectiveVisibleCount);

  const sentinelRef = useRef<HTMLDivElement | null>(null);
  const visibleCountRef = useRef(visibleCount);
  const totalCountRef = useRef(totalCount);

  const [controller] = useState<RevealController>(() =>
    createRevealController((nextVisibleCount) => {
      setVisibleCount(nextVisibleCount);
    }),
  );

  const revealOnce = useCallback(() => {
    controller.reveal(visibleCountRef.current, totalCountRef.current);
  }, [controller]);

  useEffect(() => {
    totalCountRef.current = totalCount;
  }, [totalCount]);

  useEffect(() => {
    visibleCountRef.current = visibleCount;
  }, [visibleCount]);

  useEffect(() => {
    if (!unrevealedRemain) {
      return;
    }
    const sentinel = sentinelRef.current;
    if (!sentinel || typeof IntersectionObserver === 'undefined') {
      return;
    }
    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) {
          revealOnce();
        }
      },
      { rootMargin: SENTINEL_ROOT_MARGIN },
    );
    observer.observe(sentinel);
    return () => {
      observer.disconnect();
    };
  }, [revealOnce, unrevealedRemain, effectiveVisibleCount]);

  useEffect(() => {
    if (!unrevealedRemain) {
      return;
    }
    let timer: ReturnType<typeof setTimeout> | undefined;
    const checkSentinel = () => {
      timer = undefined;
      const sentinel = sentinelRef.current;
      if (!sentinel) {
        return;
      }
      if (isSentinelWithinRevealMargin(sentinel.getBoundingClientRect().top, window.innerHeight)) {
        revealOnce();
      }
    };
    const onScroll = () => {
      if (timer !== undefined) {
        return;
      }
      timer = setTimeout(checkSentinel, SCROLL_THROTTLE_MS);
    };
    window.addEventListener('scroll', onScroll, { passive: true });
    return () => {
      window.removeEventListener('scroll', onScroll);
      if (timer !== undefined) {
        clearTimeout(timer);
      }
    };
  }, [revealOnce, unrevealedRemain, effectiveVisibleCount]);

  const empty = data !== undefined && totalCount === 0;

  return (
    <section className="for-you-page" aria-labelledby={pageHeadingId}>
      <h1 id={pageHeadingId} className="lamu-section-heading">
        For You
      </h1>
      {isPending ? <p role="status">Loading recommendations</p> : null}
      {isError ? <p role="alert">{INITIAL_ERROR}</p> : null}
      {isError ? (
        <button
          type="button"
          className="lamu-action-quiet"
          onClick={() => {
            void refetch();
          }}
        >
          Retry
        </button>
      ) : null}
      {empty ? (
        <div className="for-you-empty">
          <p>{data.hasSeeds ? EMPTY_WITH_SEEDS : EMPTY_WITHOUT_SEEDS}</p>
          <a className="lamu-action-quiet" href={LIBRARY_HREF}>
            {BROWSE_LIBRARY_LABEL}
          </a>
        </div>
      ) : null}
      {visibleRows.map((row) => {
        const rowHeadingId = `${pageHeadingId}-${row.key}`;
        const title = formatRowTitle(row);
        return (
          <section
            key={row.key}
            className="for-you-row"
            data-row-key={row.key}
            aria-labelledby={rowHeadingId}
          >
            <div className="for-you-row-header">
              <h2 id={rowHeadingId} className="for-you-row-heading">
                {title}
              </h2>
              {row.rewatch ? <span className="for-you-row-pill">{REWATCH_PILL_LABEL}</span> : null}
              {row.seeAll ? (
                <a className="for-you-row-see-all" href={seeAllHref(row)}>
                  See all {row.seeAll.count} →
                </a>
              ) : null}
            </div>
            <MovieCarousel label={title} variant="row">
              {row.items.map((item) => (
                <MovieCard
                  key={`${row.key}-${item.movie.id}`}
                  movie={item.movie}
                  onOpenMovie={onOpenMovie}
                  watched={item.movie.isWatched}
                  evidenceLine={item.evidence}
                  feedbackScopeKey={`${row.key}:${item.movie.id}`}
                  onFeedbackSaved={(flags) => patchOccurrence(row.key, item.movie.id, flags)}
                />
              ))}
            </MovieCarousel>
          </section>
        );
      })}
      {unrevealedRemain ? (
        <div className="for-you-skeleton-row" aria-hidden="true">
          <span className="for-you-skeleton-card" />
          <span className="for-you-skeleton-card" />
          <span className="for-you-skeleton-card" />
        </div>
      ) : null}
      {unrevealedRemain ? (
        <div ref={sentinelRef} className="for-you-sentinel" aria-hidden="true" />
      ) : null}
      {exhausted ? (
        <div className="for-you-end-marker">
          <p>{END_MARKER_TEXT}</p>
          <a className="lamu-action-quiet" href={EXPLORE_HREF}>
            {EXPLORE_LABEL}
          </a>
        </div>
      ) : null}
    </section>
  );
}
