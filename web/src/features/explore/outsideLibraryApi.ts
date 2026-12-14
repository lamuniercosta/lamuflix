import { useQuery } from '@tanstack/react-query';
import { client } from '../../api/client';
import type { components, operations } from '../../api/types';
import { DEFAULT_PAGE, DEFAULT_PAGE_SIZE } from '../library/filterQuery';

export type OutsideLibraryCard = components['schemas']['OutsideLibraryRecommendationResponseDto'];
export type OutsideLibraryResponse =
  components['schemas']['OutsideLibraryRecommendationsResponseDto'];
export type OutsideLibraryChoice =
  components['schemas']['SetOutsideLibraryChoiceRequest']['choice'];
export type OutsideLibraryRecommendationsOperationQuery = NonNullable<
  operations['GetOutsideLibraryRecommendations']['parameters']['query']
>;
export type OutsideLibrarySort = NonNullable<OutsideLibraryRecommendationsOperationQuery['sort']>;

export const FIRST_OUTSIDE_LIBRARY_PAGE = DEFAULT_PAGE;

export interface OutsideLibraryRecommendationsParams {
  page?: number;
  pageSize?: number;
  sort?: OutsideLibrarySort;
  seeds?: readonly string[];
  seed?: readonly string[];
  decades?: readonly number[];
  decade?: readonly number[];
}

export interface OutsideLibraryRecommendationsQuery {
  page: number;
  pageSize: number;
  sort: OutsideLibrarySort;
  seeds: string[];
  decades: number[];
}

export const DEFAULT_OUTSIDE_LIBRARY_QUERY: OutsideLibraryRecommendationsQuery = {
  page: DEFAULT_PAGE,
  pageSize: DEFAULT_PAGE_SIZE,
  sort: 'match',
  seeds: [],
  decades: [],
};

function dedupe<T>(values: readonly T[]): T[] {
  return [...new Set(values)];
}

export function normalizeOutsideLibraryParams(
  input: number | OutsideLibraryRecommendationsParams = FIRST_OUTSIDE_LIBRARY_PAGE,
): OutsideLibraryRecommendationsQuery {
  const params = typeof input === 'number' ? { page: input } : input;
  return {
    page: params.page ?? DEFAULT_PAGE,
    pageSize: params.pageSize ?? DEFAULT_PAGE_SIZE,
    sort: params.sort ?? DEFAULT_OUTSIDE_LIBRARY_QUERY.sort,
    seeds: dedupe([...(params.seeds ?? []), ...(params.seed ?? [])]),
    decades: dedupe([...(params.decades ?? []), ...(params.decade ?? [])]),
  };
}

export function outsideLibraryQueryKey(
  pageOrParams: number | OutsideLibraryRecommendationsParams = FIRST_OUTSIDE_LIBRARY_PAGE,
) {
  return ['outsideLibraryRecommendations', normalizeOutsideLibraryParams(pageOrParams)] as const;
}

export class OutsideLibraryError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`Outside-library recommendation request failed with status ${status}`);
    this.status = status;
  }
}

export async function fetchOutsideLibraryRecommendations({
  page,
  pageSize,
  sort,
  seeds,
  seed,
  decades,
  decade,
  signal,
}: OutsideLibraryRecommendationsParams & {
  signal?: AbortSignal;
} = {}): Promise<OutsideLibraryResponse> {
  const query = normalizeOutsideLibraryParams({
    page,
    pageSize,
    sort,
    seeds,
    seed,
    decades,
    decade,
  });
  const { data, error, response } = await client.GET('/api/recommendations/not-in-library', {
    params: {
      query: {
        page: query.page,
        pageSize: query.pageSize,
        sort: query.sort,
        seed: query.seeds.length > 0 ? query.seeds : undefined,
        decade: query.decades.length > 0 ? query.decades : undefined,
      },
    },
    signal,
  });
  const status = response.status;
  if (error || data === undefined) {
    throw new OutsideLibraryError(status);
  }
  return data;
}

export function useOutsideLibraryRecommendations(
  pageOrParams: number | OutsideLibraryRecommendationsParams = FIRST_OUTSIDE_LIBRARY_PAGE,
) {
  const query = normalizeOutsideLibraryParams(pageOrParams);
  return useQuery<OutsideLibraryResponse, OutsideLibraryError>({
    queryKey: outsideLibraryQueryKey(query),
    retry: false,
    staleTime: Infinity,
    queryFn: async ({ signal }) => fetchOutsideLibraryRecommendations({ ...query, signal }),
  });
}

export class OutsideLibraryMutationError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`Outside-library choice request failed with status ${status}`);
    this.status = status;
  }
}

function assertChoiceRequestSucceeded(status: number): void {
  if (status !== 204) {
    throw new OutsideLibraryMutationError(status);
  }
}

export async function recordOutsideLibraryChoice(
  tmdbId: number,
  choice: OutsideLibraryChoice,
): Promise<void> {
  const { response } = await client.PUT('/api/recommendations/not-in-library/{tmdbId}/choice', {
    params: { path: { tmdbId } },
    body: { choice },
  });
  assertChoiceRequestSucceeded(response.status);
}

export async function removeOutsideLibraryChoice(tmdbId: number): Promise<void> {
  const { response } = await client.DELETE('/api/recommendations/not-in-library/{tmdbId}/choice', {
    params: { path: { tmdbId } },
  });
  assertChoiceRequestSucceeded(response.status);
}
