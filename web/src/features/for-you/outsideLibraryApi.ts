import { useQuery } from '@tanstack/react-query';
import { client } from '../../api/client';
import type { components } from '../../api/types';

export type OutsideLibraryCard = components['schemas']['OutsideLibraryRecommendationResponseDto'];
export type OutsideLibraryResponse =
  components['schemas']['OutsideLibraryRecommendationsResponseDto'];
export type OutsideLibraryChoice =
  components['schemas']['SetOutsideLibraryChoiceRequest']['choice'];

export const FIRST_OUTSIDE_LIBRARY_PAGE = 1;

export function outsideLibraryQueryKey(page: number) {
  return ['outsideLibraryRecommendations', page] as const;
}

export class OutsideLibraryError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`Outside-library recommendation request failed with status ${status}`);
    this.status = status;
  }
}

export async function fetchOutsideLibraryRecommendations({
  page = FIRST_OUTSIDE_LIBRARY_PAGE,
  signal,
}: { page?: number; signal?: AbortSignal } = {}): Promise<OutsideLibraryResponse> {
  const { data, error, response } = await client.GET('/api/recommendations/not-in-library', {
    params: { query: { page } },
    signal,
  });
  const status = response.status;
  if (error || data === undefined) {
    throw new OutsideLibraryError(status);
  }
  return data;
}

export function useOutsideLibraryRecommendations(page: number = FIRST_OUTSIDE_LIBRARY_PAGE) {
  return useQuery<OutsideLibraryResponse, OutsideLibraryError>({
    queryKey: outsideLibraryQueryKey(page),
    retry: false,
    staleTime: Infinity,
    queryFn: async ({ signal }) => fetchOutsideLibraryRecommendations({ page, signal }),
  });
}

export class OutsideLibraryMutationError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`Outside-library choice request failed with status ${status}`);
    this.status = status;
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
  if (response.status !== 204) {
    throw new OutsideLibraryMutationError(response.status);
  }
}

export async function removeOutsideLibraryChoice(tmdbId: number): Promise<void> {
  const { response } = await client.DELETE('/api/recommendations/not-in-library/{tmdbId}/choice', {
    params: { path: { tmdbId } },
  });
  if (response.status !== 204) {
    throw new OutsideLibraryMutationError(response.status);
  }
}
