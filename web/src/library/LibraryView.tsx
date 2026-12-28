import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { client } from '../api/client';
import { subscribeToRouteChange } from '../features/app-navigation/appNavigation';
import {
  currentYearExtent,
  parseFilterQuery,
  toCanonicalApiQuery,
  toUrlQuery,
} from '../features/library/filterQuery';
import type { FilterQuery } from '../features/library/filterQuery';
import type { components } from '../api/types';
import { actorIdsParams, fetchPeople } from './peopleQuery';
import LibraryBrowseView from './LibraryBrowseView';
import LibraryErrorBoundary from './LibraryErrorBoundary';
import './library.css';
import './browse.css';

type MovieSummary = components['schemas']['MovieSummaryResponse'];
type GenreDto = components['schemas']['GenreDto'];
type FolderCollectionDto = components['schemas']['FolderCollectionDto'];
type PersonDto = components['schemas']['PersonDto'];
type DirectorDto = components['schemas']['DirectorDto'];

function GenreDtoList(value: unknown): GenreDto[] {
  return Array.isArray(value) ? (value as GenreDto[]) : [];
}

function FolderCollectionDtoList(value: unknown): FolderCollectionDto[] {
  return Array.isArray(value) ? (value as FolderCollectionDto[]) : [];
}

function PersonDtoList(value: unknown): PersonDto[] {
  return Array.isArray(value) ? (value as PersonDto[]) : [];
}

function mergeActorNames(
  current: ReadonlyMap<string, string>,
  actors: readonly PersonDto[],
): ReadonlyMap<string, string> {
  const next = new Map(current);
  for (const actor of actors) {
    next.set(String(actor.id), String(actor.name ?? ''));
  }
  return next;
}

function DirectorDtoList(value: unknown): DirectorDto[] {
  return Array.isArray(value) ? (value as DirectorDto[]) : [];
}

function replaceQuery(next: FilterQuery, currentYear: number): void {
  try {
    const search = toUrlQuery(next, currentYear);
    const path = window.location.pathname || '/';
    window.history.replaceState(null, '', search ? `${path}?${search}` : path);
  } catch {
    /* history is unavailable in this environment */
  }
}

export interface LibraryViewProps {
  leadingItem?: MovieSummary | null;
  inWatchlist?: boolean;
  query?: FilterQuery;
  routeKey?: number;
  routePath?: string;
  onQueryChange?: (next: FilterQuery, options?: { replace?: boolean }) => void;
  onOpenMovie?: (id: string | number) => void;
}

export default function LibraryView({
  leadingItem,
  inWatchlist = false,
  query: controlledQuery,
  routeKey,
  routePath,
  onQueryChange,
  onOpenMovie,
}: LibraryViewProps) {
  const [internalQuery, setInternalQuery] = useState<FilterQuery>(() =>
    parseFilterQuery(window.location.search),
  );
  const [currentYear] = useState(() => currentYearExtent(new Date()));
  const integrated = controlledQuery != null;

  const syncFromUrl = useCallback(() => {
    if (!integrated) {
      setInternalQuery(parseFilterQuery(window.location.search));
    }
  }, [integrated]);

  useEffect(() => {
    if (integrated) {
      return;
    }
    return subscribeToRouteChange(syncFromUrl);
  }, [syncFromUrl, integrated]);

  const prevWatchlist = useRef(inWatchlist);
  useEffect(() => {
    if (prevWatchlist.current !== inWatchlist) {
      prevWatchlist.current = inWatchlist;
      syncFromUrl();
    }
  }, [inWatchlist, syncFromUrl]);

  const query = controlledQuery ?? internalQuery;

  const handleQueryChange = useCallback(
    (value: unknown) => {
      const next = parseFilterQuery(value);
      if (integrated) {
        onQueryChange?.(next);
      } else {
        replaceQuery(next, currentYear);
        setInternalQuery(next);
      }
    },
    [currentYear, integrated, onQueryChange],
  );

  const handlePageChange = useCallback(
    (page: number) => {
      const next = parseFilterQuery(query);
      next.page = page;
      if (integrated) {
        onQueryChange?.(next);
      } else {
        replaceQuery(next, currentYear);
        setInternalQuery(next);
      }
      try {
        window.scrollTo(0, 0);
      } catch {
        /* scroll unavailable in this environment */
      }
    },
    [query, currentYear, integrated, onQueryChange],
  );

  const handleClearFilters = useCallback(() => {
    const next = parseFilterQuery({});
    next.unknown = { ...query.unknown };
    if (integrated) {
      onQueryChange?.(next);
    } else {
      replaceQuery(next, currentYear);
      setInternalQuery(next);
    }
  }, [query, currentYear, integrated, onQueryChange]);

  const apiUrl = useMemo(() => toCanonicalApiQuery(query, currentYear), [query, currentYear]);

  const genresQuery = useQuery({
    queryKey: ['genres'],
    queryFn: async () => {
      const { data, error } = await client.GET('/api/genres');
      if (error) {
        throw new Error('Genres could not be loaded.');
      }
      return data;
    },
  });

  const folderCollectionsQuery = useQuery({
    queryKey: ['folderCollections'],
    queryFn: async () => {
      const { data, error } = await client.GET('/api/folder-collections');
      if (error) {
        throw new Error('Collections could not be loaded.');
      }
      return data;
    },
  });

  const directorsQuery = useQuery({
    queryKey: ['directors'],
    queryFn: async () => {
      const { data, error } = await client.GET('/api/directors');
      if (error) {
        throw new Error('Directors could not be loaded.');
      }
      return data;
    },
  });

  const [knownActorNames, setKnownActorNames] = useState<ReadonlyMap<string, string>>(
    () => new Map(),
  );
  const rememberActorName = useCallback((id: string, name: string) => {
    setKnownActorNames((current) =>
      current.get(id) === name ? current : new Map(current).set(id, name),
    );
  }, []);

  const selectedActorIds = [...new Set((query.actorIds ?? []).map(String))].sort();
  const actorsQuery = useQuery({
    queryKey: ['people', 'actorIds', selectedActorIds],
    enabled: selectedActorIds.length > 0,
    queryFn: async ({ signal }) => {
      try {
        return await fetchPeople(actorIdsParams(selectedActorIds), signal);
      } catch (error) {
        throw signal.aborted ? error : new Error('Cast could not be loaded.');
      }
    },
  });

  const [prevActorsData, setPrevActorsData] = useState(actorsQuery.data);
  if (actorsQuery.data !== prevActorsData) {
    setPrevActorsData(actorsQuery.data);
    setKnownActorNames((current) => mergeActorNames(current, PersonDtoList(actorsQuery.data)));
  }

  const knownActors = useMemo<PersonDto[]>(() => {
    const names = new Map(knownActorNames);
    for (const actor of PersonDtoList(actorsQuery.data)) {
      names.set(String(actor.id), String(actor.name ?? ''));
    }
    return [...names.entries()].map(([id, name]) => ({ id: Number(id), name }) as PersonDto);
  }, [knownActorNames, actorsQuery.data]);

  return (
    <LibraryErrorBoundary resetKey={apiUrl} clearFilters={handleClearFilters}>
      <LibraryBrowseView
        query={query}
        currentYear={currentYear}
        onQueryChange={handleQueryChange}
        onClearFilters={handleClearFilters}
        onPageChange={handlePageChange}
        leadingItem={leadingItem}
        inWatchlist={inWatchlist}
        routeKey={routeKey}
        routePath={routePath}
        integrated={integrated}
        onOpenMovie={onOpenMovie}
        genres={GenreDtoList(genresQuery.data)}
        folderCollections={FolderCollectionDtoList(folderCollectionsQuery.data)}
        actors={knownActors}
        onActorNameKnown={rememberActorName}
        directors={DirectorDtoList(directorsQuery.data)}
        genresError={genresQuery.error}
        folderCollectionsError={folderCollectionsQuery.error}
        actorsError={actorsQuery.error}
        directorsError={directorsQuery.error}
        directorsLoading={directorsQuery.isLoading}
        onRetryDirectors={() => void directorsQuery.refetch()}
      />
    </LibraryErrorBoundary>
  );
}
