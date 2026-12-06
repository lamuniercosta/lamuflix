import { useQuery } from '@tanstack/react-query';
import { client } from '../../api/client';
import type { components } from '../../api/types';

export type OutsideLibraryCard = components['schemas']['OutsideLibraryRecommendation'];
export type OutsideLibraryChoice =
  components['schemas']['SetOutsideLibraryChoiceRequest']['choice'];

export const outsideLibraryQueryKey = ['outsideLibraryRecommendations'] as const;

export class OutsideLibraryError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`Outside-library recommendation request failed with status ${status}`);
    this.status = status;
  }
}

export async function fetchOutsideLibraryRecommendations({
  signal,
}: { signal?: AbortSignal } = {}): Promise<OutsideLibraryCard[]> {
  const { data, error, response } = await client.GET('/api/recommendations/not-in-library', {
    signal,
  });
  const status = response.status;
  if (error || data === undefined) {
    throw new OutsideLibraryError(status);
  }
  return data;
}

export function useOutsideLibraryRecommendations() {
  return useQuery<OutsideLibraryCard[], OutsideLibraryError>({
    queryKey: outsideLibraryQueryKey,
    retry: false,
    queryFn: async ({ signal }) => fetchOutsideLibraryRecommendations({ signal }),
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
