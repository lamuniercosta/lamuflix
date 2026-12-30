import { describe, expect, it } from 'vitest';
import { DEFAULT_PAGE, DEFAULT_PAGE_SIZE } from '../library/filterQuery';
import {
  parseExploreQuery,
  serializeExploreQuery,
  toggleExploreDecade,
  toggleExploreSeed,
  withExploreSort,
  type ExploreQueryState,
} from './exploreQuery';

const DEFAULT_STATE: ExploreQueryState = {
  page: DEFAULT_PAGE,
  pageSize: DEFAULT_PAGE_SIZE,
  sort: 'match',
  seeds: [],
  decades: [],
};

describe('parseExploreQuery', () => {
  it('returns page 1, match sort, page size 20 and no filters for empty input', () => {
    expect(parseExploreQuery()).toEqual(DEFAULT_STATE);
    expect(parseExploreQuery('')).toEqual(DEFAULT_STATE);
    expect(parseExploreQuery('?')).toEqual(DEFAULT_STATE);
    expect(parseExploreQuery(new URLSearchParams())).toEqual(DEFAULT_STATE);
  });

  it('parses page, sort, repeated seeds and repeated decades', () => {
    expect(
      parseExploreQuery('?page=3&sort=year&seed=movie:11&seed=tmdb:22&decade=1990&decade=2000'),
    ).toEqual({
      page: 3,
      pageSize: DEFAULT_PAGE_SIZE,
      sort: 'year',
      seeds: ['movie:11', 'tmdb:22'],
      decades: [1990, 2000],
    });
  });

  it('parses title sort and a non-default page size', () => {
    expect(parseExploreQuery('?sort=title&pageSize=50')).toEqual({
      ...DEFAULT_STATE,
      sort: 'title',
      pageSize: 50,
    });
  });

  it('deduplicates repeated seeds and decades, preserving order', () => {
    expect(
      parseExploreQuery(
        '?seed=tmdb:2&seed=movie:1&seed=tmdb:2&decade=2000&decade=1990&decade=2000',
      ),
    ).toEqual({
      ...DEFAULT_STATE,
      seeds: ['tmdb:2', 'movie:1'],
      decades: [2000, 1990],
    });
  });

  it.each([
    '?page=0',
    '?page=-1',
    '?page=abc',
    '?page=1.5',
    '?page=',
    '?page=1&page=2',
    '?sort=bogus',
    '?sort=',
    '?seed=movie:0',
    '?seed=movie:',
    '?seed=other:1',
    '?seed=',
    '?decade=1991',
    '?decade=999',
    '?decade=10000',
    '?decade=abc',
    '?decade=',
    '?page=2&sort=year&seed=movie:1&decade=1991',
  ])('falls back to page 1, match and no filters for invalid input %s', (search) => {
    expect(parseExploreQuery(search)).toEqual(DEFAULT_STATE);
  });

  it('parses a valid absolute URL string', () => {
    expect(
      parseExploreQuery('https://example.test/explore?page=2&sort=title&seed=movie:11'),
    ).toEqual({
      ...DEFAULT_STATE,
      page: 2,
      sort: 'title',
      seeds: ['movie:11'],
    });
  });
});

describe('serializeExploreQuery', () => {
  it('serialises the default state to an empty string', () => {
    expect(serializeExploreQuery(DEFAULT_STATE)).toBe('');
  });

  it('repeats seed and decade parameters and omits defaults', () => {
    expect(
      serializeExploreQuery({
        page: 3,
        pageSize: DEFAULT_PAGE_SIZE,
        sort: 'year',
        seeds: ['movie:11', 'tmdb:22'],
        decades: [1990, 2000],
      }),
    ).toBe('page=3&sort=year&seed=movie%3A11&seed=tmdb%3A22&decade=1990&decade=2000');
  });

  it('round-trips through parseExploreQuery', () => {
    const state: ExploreQueryState = {
      page: 2,
      pageSize: 50,
      sort: 'title',
      seeds: ['tmdb:7'],
      decades: [1980],
    };
    expect(parseExploreQuery(`?${serializeExploreQuery(state)}`)).toEqual(state);
  });
});

describe('explore query transitions', () => {
  const state: ExploreQueryState = {
    page: 4,
    pageSize: DEFAULT_PAGE_SIZE,
    sort: 'match',
    seeds: ['movie:11'],
    decades: [1990],
  };

  it('falls back to match sort for an invalid sort change', () => {
    expect(withExploreSort(state, 'bogus')).toEqual({ ...state, page: 1, sort: 'match' });
  });

  it('toggles a seed and resets page to 1', () => {
    expect(toggleExploreSeed(state, 'tmdb:22')).toEqual({
      ...state,
      page: 1,
      seeds: ['movie:11', 'tmdb:22'],
    });
    expect(toggleExploreSeed(state, 'movie:11')).toEqual({ ...state, page: 1, seeds: [] });
  });

  it('toggles a decade and resets page to 1', () => {
    expect(toggleExploreDecade(state, 2000)).toEqual({
      ...state,
      page: 1,
      decades: [1990, 2000],
    });
    expect(toggleExploreDecade(state, 1990)).toEqual({ ...state, page: 1, decades: [] });
  });

  it('leaves state unchanged for an invalid toggle value', () => {
    expect(toggleExploreSeed(state, 'bogus')).toEqual(state);
    expect(toggleExploreDecade(state, 1991)).toEqual(state);
  });
});
