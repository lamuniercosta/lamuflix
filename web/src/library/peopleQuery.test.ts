import { describe, expect, it } from 'vitest';
import { actorIdsParams, actorSearchParams, movieCastParams } from './peopleQuery';

describe('peopleQuery scoped lookups', () => {
  it('builds an actorIds lookup with role=actor', () => {
    expect(actorIdsParams(['2', 1])).toEqual({
      query: { role: 'actor', actorIds: [2, 1] },
    });
  });

  it('builds a search lookup with the requested limit', () => {
    expect(actorSearchParams('Ada', 8)).toEqual({
      query: { role: 'actor', search: 'Ada', limit: 8 },
    });
  });

  it('builds a movie cast lookup by movieId', () => {
    expect(movieCastParams(7)).toEqual({
      query: { role: 'actor', movieId: 7 },
    });
  });
});
