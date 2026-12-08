import { useQuery } from '@tanstack/react-query';
import { client } from '../../api/client';
import type { components } from '../../api/types';

export type OutsideLibraryCard = components['schemas']['OutsideLibraryRecommendation'];
export type OutsideLibraryResponse =
  components['schemas']['OutsideLibraryRecommendationsResponseDto'];
export type OutsideLibraryChoice =
  components['schemas']['SetOutsideLibraryChoiceRequest']['choice'];

export const FIRST_OUTSIDE_LIBRARY_BATCH = 1;

export function outsideLibraryQueryKey(batch: number) {
  return ['outsideLibraryRecommendations', batch] as const;
}

export class OutsideLibraryError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`Outside-library recommendation request failed with status ${status}`);
    this.status = status;
  }
}

export async function fetchOutsideLibraryRecommendations({
  batch = FIRST_OUTSIDE_LIBRARY_BATCH,
  signal,
}: { batch?: number; signal?: AbortSignal } = {}): Promise<OutsideLibraryResponse> {
  const { data, error, response } = await client.GET('/api/recommendations/not-in-library', {
    params: { query: { batch } },
    signal,
  });
  const status = response.status;
  if (error || data === undefined) {
    throw new OutsideLibraryError(status);
  }
  return data;
}

export function useOutsideLibraryRecommendations(batch: number = FIRST_OUTSIDE_LIBRARY_BATCH) {
  return useQuery<OutsideLibraryResponse, OutsideLibraryError>({
    queryKey: outsideLibraryQueryKey(batch),
    retry: false,
    staleTime: Infinity,
    queryFn: async ({ signal }) => fetchOutsideLibraryRecommendations({ batch, signal }),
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
