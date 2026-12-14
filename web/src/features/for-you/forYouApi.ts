import { useQuery } from '@tanstack/react-query';
import { client } from '../../api/client';
import type { components } from '../../api/types';

export type ForYouRecommendation = components['schemas']['RecommendedMovieDto'];

export type ForYouRows = components['schemas']['RecommendationRowsDto'];
export type ForYouRow = components['schemas']['RecommendationRowDto'];
export type ForYouRowItem = components['schemas']['RecommendationRowItemDto'];

export const forYouRowsQueryKey = ['forYouRows'] as const;

export class ForYouError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`For You request failed with status ${status}`);
    this.status = status;
  }
}

export async function fetchForYouRows(signal?: AbortSignal): Promise<ForYouRows> {
  const { data, error, response } = await client.GET('/api/recommendations/rows', { signal });
  if (error || data === undefined) {
    throw new ForYouError((response as unknown as Response).status);
  }
  return data;
}

export function useForYouRows() {
  return useQuery<ForYouRows, ForYouError>({
    queryKey: forYouRowsQueryKey,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
    refetchOnMount: 'always',
    retry: false,
    queryFn: ({ signal }) => fetchForYouRows(signal),
  });
}
