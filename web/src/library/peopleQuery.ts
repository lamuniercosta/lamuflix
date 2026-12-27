import { client } from '../api/client';
import type { paths } from '../api/types';

export type GetPeopleQuery = paths['/api/people']['get']['parameters']['query'];

export function actorIdsParams(actorIds: readonly (string | number)[]): { query: GetPeopleQuery } {
  return {
    query: {
      role: 'actor',
      actorIds: actorIds.map((id) => Number(id)),
    },
  };
}

export function actorSearchParams(search: string, limit: number): { query: GetPeopleQuery } {
  return {
    query: {
      role: 'actor',
      search,
      limit,
    },
  };
}

export function movieCastParams(movieId: string | number): { query: GetPeopleQuery } {
  return {
    query: {
      role: 'actor',
      movieId: Number(movieId),
    },
  };
}

export async function fetchPeople(params: { query: GetPeopleQuery }, signal?: AbortSignal) {
  const { data, error, response } = await client.GET('/api/people', { params, signal });
  if (error || !data) {
    throw new Error(`People request failed (${response.status})`);
  }
  return data;
}
