import { describe, expect, it } from 'vitest';
import {
  isRatingActive,
  normalizeRatingValue,
  parseFilterQuery,
  parseSortSelection,
  toApiQuery,
  toUrlQuery,
} from './filterQuery';

describe('filterQuery compact URL and canonical API query', () => {
  it('omits defaults and inactive groups for an empty URL', () => {
    expect(toUrlQuery('')).toBe('');
    expect(toApiQuery('')).toBe('sort=Title&direction=Ascending&page=1&pageSize=20');
  });

  it('keeps all three runtime keys when active', () => {
    const url = 'runtimeMin=60&runtimeMax=&runtimeIncludeUnknown=false';
    expect(toUrlQuery(url)).toBe(url);
    expect(toApiQuery(url)).toBe(url + '&sort=Title&direction=Ascending&page=1&pageSize=20');
  });

  it('keeps both year keys when active', () => {
    const url = 'yearMin=2000&yearMax=';
    expect(toUrlQuery(url)).toBe(url);
  });

  it('serializes extent ends as empty strings', () => {
    expect(toUrlQuery('runtimeMin=0&runtimeMax=240&runtimeIncludeUnknown=false')).toBe('');
  });

  it('preserves repeated array order', () => {
    const url = 'genreIds=2&genreIds=1&statuses=Pending&statuses=Failed';
    expect(toUrlQuery(url)).toBe(url);
  });

  it('maps IMDb to Rating', () => {
    expect(toApiQuery('sort=IMDb&direction=Descending')).toBe(
      'sort=Rating&direction=Descending&page=1&pageSize=20',
    );
  });

  it('omits statuses when no chips are selected', () => {
    expect(toUrlQuery('statuses=')).toBe('');
  });

  it('preserves supplied pageSize and inWatchlist', () => {
    expect(toApiQuery('pageSize=50&inWatchlist=true&sort=Title')).toBe(
      'sort=Title&direction=Ascending&page=1&pageSize=50&inWatchlist=true',
    );
  });

  it('keeps unknown keys in the URL but out of the API query', () => {
    expect(toUrlQuery('foo=bar')).toBe('foo=bar');
    expect(toApiQuery('foo=bar')).toBe('sort=Title&direction=Ascending&page=1&pageSize=20');
  });
});

describe('filterQuery rating range', () => {
  it('preserves absent versus present-with-empty rating bounds', () => {
    expect(parseFilterQuery('minRating=7&maxRating=').minRating).toBe('7');
    expect(parseFilterQuery('minRating=7&maxRating=').maxRating).toBe('');
    expect(parseFilterQuery('minRating=&maxRating=').minRating).toBe('');
    expect(parseFilterQuery('minRating=&maxRating=').maxRating).toBe('');
    expect(parseFilterQuery('yearMin=2000').minRating).toBeNull();
  });

  it('emits both canonical rating keys for an active full span', () => {
    expect(toUrlQuery('minRating=0&maxRating=10')).toBe('minRating=0&maxRating=10');
    expect(toUrlQuery('minRating=&maxRating=')).toBe('minRating=&maxRating=');
  });

  it('emits the shortest invariant form with at most one fractional digit', () => {
    expect(toUrlQuery('minRating=07.0&maxRating=7.5')).toBe('minRating=7&maxRating=7.5');
    expect(toUrlQuery('minRating=0&maxRating=10')).toBe('minRating=0&maxRating=10');
    expect(toUrlQuery('minRating=10&maxRating=10')).toBe('minRating=10&maxRating=10');
  });

  it('normalizes slider float noise on interaction only', () => {
    expect(normalizeRatingValue('7.300000000000001')).toBe('7.3');
    expect(normalizeRatingValue(7.3)).toBe('7.3');
    expect(normalizeRatingValue(10)).toBe('10');
    expect(normalizeRatingValue('')).toBe('');
    expect(normalizeRatingValue(null)).toBe('');
    expect(normalizeRatingValue('7.300000000000001')).not.toBe('7.300000000000001');
  });

  it('passes raw invalid and partial rating groups through without repair', () => {
    expect(toUrlQuery('minRating=abc&maxRating=5')).toBe('minRating=abc&maxRating=5');
    expect(toUrlQuery('minRating=7')).toBe('minRating=7');
    expect(toUrlQuery('maxRating=9')).toBe('maxRating=9');
    expect(toUrlQuery('minRating=7.00&maxRating=9')).toBe('minRating=7.00&maxRating=9');
    expect(toUrlQuery('minRating=8&maxRating=7')).toBe('minRating=8&maxRating=7');
    expect(toUrlQuery('minRating=11&maxRating=10')).toBe('minRating=11&maxRating=10');
    expect(toUrlQuery('minRating=%207&maxRating=9')).toBe('minRating=+7&maxRating=9');
  });

  it('uses presence rather than value or extent comparison for activation', () => {
    expect(isRatingActive(0, 10)).toBe(true);
    expect(isRatingActive('', '')).toBe(true);
    expect(isRatingActive('0', '10')).toBe(true);
    expect(isRatingActive(7, null)).toBe(false);
    expect(isRatingActive(null, null)).toBe(false);
    expect(isRatingActive('abc', 5)).toBe(false);
    expect(isRatingActive(8, 7)).toBe(false);
    expect(isRatingActive('7.00', 9)).toBe(false);
  });
});

describe('filterQuery folderCollection', () => {
  it('parses a single folder collection name', () => {
    expect(parseFilterQuery('folderCollection=Dune%20Collection').folderCollection).toBe(
      'Dune Collection',
    );
    expect(parseFilterQuery('').folderCollection).toBeNull();
  });

  it('rejects empty, whitespace, path separator and repeated folder collections', () => {
    for (const input of [
      'folderCollection=',
      'folderCollection=%20%20',
      'folderCollection=Bond%2FCollection',
      'folderCollection=Bond%5CCollection',
      'folderCollection=One&folderCollection=Two',
    ]) {
      expect(parseFilterQuery(input).folderCollection).toBeNull();
    }
  });

  it('keeps folderCollection in the compact URL and the canonical API query', () => {
    expect(toUrlQuery('folderCollection=Dune%20Collection')).toBe(
      'folderCollection=Dune+Collection',
    );
    expect(toUrlQuery('folderCollection=Dune%20Collection&page=1&sort=Title')).toBe(
      'folderCollection=Dune+Collection',
    );
    expect(toUrlQuery('folderCollection=Bond%2FCollection')).toBe('');
    expect(toApiQuery('folderCollection=Dune%20Collection')).toBe(
      'folderCollection=Dune+Collection&sort=Title&direction=Ascending&page=1&pageSize=20',
    );
    expect(toApiQuery('folderCollection=Bond%2FCollection')).toBe(
      'sort=Title&direction=Ascending&page=1&pageSize=20',
    );
  });
});
describe('filterQuery director scalar', () => {
  it('preserves a raw nonempty directorId', () => {
    expect(parseFilterQuery('directorId=7').directorId).toBe('7');
    expect(toUrlQuery('directorId=7')).toBe('directorId=7');
  });

  it('keeps the first occurrence when duplicate directorId keys appear', () => {
    expect(parseFilterQuery('directorId=7&directorId=9').directorId).toBe('7');
    expect(toUrlQuery('directorId=7&directorId=9')).toBe('directorId=7');
  });

  it('omits an empty directorId and clears it on commit', () => {
    const query = parseFilterQuery('directorId=&text=dune');
    expect(query.directorId).toBe('');
    expect(toUrlQuery(query)).toBe('text=dune');

    query.directorId = '';
    query.page = 1;
    expect(toUrlQuery(query)).toBe('text=dune');
  });

  it('survives a malformed raw scalar parse/serialize/commit roundtrip', () => {
    const query = parseFilterQuery('directorId=abc&page=3');
    expect(query.directorId).toBe('abc');

    query.page = 1;
    expect(toUrlQuery(query)).toBe('directorId=abc');
    expect(parseFilterQuery(toUrlQuery(query)).directorId).toBe('abc');
  });
});

describe('filterQuery direction validation', () => {
  it('defaults an unsupported direction instead of serializing it', () => {
    expect(toApiQuery('direction=banana')).toBe(
      'sort=Title&direction=Ascending&page=1&pageSize=20',
    );
    expect(parseFilterQuery('direction=banana').direction).toBe('Ascending');
    expect(parseFilterQuery({ direction: 'banana' }).direction).toBe('Ascending');
  });
});

describe('filterQuery sort literal typing', () => {
  it('rejects unknown or malformed select values without repair', () => {
    for (const value of ['Bogus|Ascending', 'Year|Sideways', 'Year', 'Year|', '|Ascending', '']) {
      expect(parseSortSelection(value)).toBeNull();
    }
  });
});
