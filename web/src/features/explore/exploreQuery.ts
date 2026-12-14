import { DEFAULT_PAGE, DEFAULT_PAGE_SIZE } from '../library/filterQuery';

export type ExploreSort = 'match' | 'title' | 'year';

export const DEFAULT_EXPLORE_SORT: ExploreSort = 'match';
export const EXPLORE_SORTS: readonly ExploreSort[] = ['match', 'title', 'year'];

export interface ExploreQueryState {
  page: number;
  pageSize: number;
  sort: ExploreSort;
  seeds: string[];
  decades: number[];
}

export type ExploreQuery = ExploreQueryState;

export const DEFAULT_EXPLORE_QUERY: ExploreQueryState = {
  page: DEFAULT_PAGE,
  pageSize: DEFAULT_PAGE_SIZE,
  sort: DEFAULT_EXPLORE_SORT,
  seeds: [],
  decades: [],
};

const SEED_PATTERN = /^(movie|tmdb):[1-9][0-9]*$/;
const POSITIVE_INTEGER_PATTERN = /^[1-9][0-9]*$/;
const MAX_INT32 = 2147483647;
const MIN_DECADE = 1000;
const MAX_DECADE = 9990;
const MIN_PAGE_SIZE = 1;
const MAX_PAGE_SIZE = 100;

export function isExploreSort(value: unknown): value is ExploreSort {
  return value === 'match' || value === 'title' || value === 'year';
}

export function isValidExploreSeed(value: unknown): value is string {
  if (typeof value !== 'string' || !SEED_PATTERN.test(value)) {
    return false;
  }
  const id = Number(value.slice(value.indexOf(':') + 1));
  return Number.isSafeInteger(id) && id <= MAX_INT32;
}

export function isValidExploreDecade(value: unknown): value is number {
  return (
    typeof value === 'number' &&
    Number.isInteger(value) &&
    value >= MIN_DECADE &&
    value <= MAX_DECADE &&
    value % 10 === 0
  );
}

function defaultState(): ExploreQueryState {
  return { ...DEFAULT_EXPLORE_QUERY, seeds: [], decades: [] };
}

function dedupe<T>(values: readonly T[]): T[] {
  return [...new Set(values)];
}

function parsePositiveInt(value: string): number | null {
  if (!POSITIVE_INTEGER_PATTERN.test(value)) {
    return null;
  }
  const parsed = Number(value);
  return Number.isSafeInteger(parsed) && parsed <= MAX_INT32 ? parsed : null;
}

function toSearchParams(input: string | URLSearchParams | URL | undefined): URLSearchParams {
  if (input instanceof URLSearchParams) {
    return input;
  }
  if (input instanceof URL) {
    return input.searchParams;
  }
  if (typeof input !== 'string') {
    return new URLSearchParams();
  }
  const trimmed = input.trim();
  if (trimmed.startsWith('http://') || trimmed.startsWith('https://')) {
    try {
      return new URL(trimmed).searchParams;
    } catch {
      return new URLSearchParams();
    }
  }
  return new URLSearchParams(trimmed.startsWith('?') ? trimmed.slice(1) : trimmed);
}

export function parseExploreQuery(input?: string | URLSearchParams | URL): ExploreQueryState {
  const params = toSearchParams(input);

  const pageValues = params.getAll('page');
  const pageSizeValues = params.getAll('pageSize');
  const sortValues = params.getAll('sort');
  const seedValues = params.getAll('seed');
  const decadeValues = params.getAll('decade');

  if (pageValues.length > 1 || pageSizeValues.length > 1 || sortValues.length > 1) {
    return defaultState();
  }

  let page = DEFAULT_PAGE;
  if (pageValues.length === 1) {
    const parsed = parsePositiveInt(pageValues[0]);
    if (parsed === null) {
      return defaultState();
    }
    page = parsed;
  }

  let pageSize = DEFAULT_PAGE_SIZE;
  if (pageSizeValues.length === 1) {
    const parsed = parsePositiveInt(pageSizeValues[0]);
    if (parsed === null || parsed < MIN_PAGE_SIZE || parsed > MAX_PAGE_SIZE) {
      return defaultState();
    }
    pageSize = parsed;
  }

  let sort: ExploreSort = DEFAULT_EXPLORE_SORT;
  if (sortValues.length === 1) {
    if (!isExploreSort(sortValues[0])) {
      return defaultState();
    }
    sort = sortValues[0];
  }

  if (!seedValues.every((value) => isValidExploreSeed(value))) {
    return defaultState();
  }

  const decades: number[] = [];
  for (const value of decadeValues) {
    const parsed = parsePositiveInt(value);
    if (parsed === null || !isValidExploreDecade(parsed)) {
      return defaultState();
    }
    decades.push(parsed);
  }

  return {
    page,
    pageSize,
    sort,
    seeds: dedupe(seedValues),
    decades: dedupe(decades),
  };
}

function boundedIntOr(value: unknown, minimum: number, maximum: number, fallback: number): number {
  return typeof value === 'number' &&
    Number.isInteger(value) &&
    value >= minimum &&
    value <= maximum
    ? value
    : fallback;
}

export function normalizeExploreQuery(
  input: Partial<ExploreQueryState> | undefined,
): ExploreQueryState {
  if (!input) {
    return defaultState();
  }
  const page = boundedIntOr(input.page, DEFAULT_PAGE, MAX_INT32, DEFAULT_PAGE);
  const pageSize = boundedIntOr(input.pageSize, MIN_PAGE_SIZE, MAX_PAGE_SIZE, DEFAULT_PAGE_SIZE);
  return {
    page,
    pageSize,
    sort: isExploreSort(input.sort) ? input.sort : DEFAULT_EXPLORE_SORT,
    seeds: dedupe((input.seeds ?? []).filter((value) => isValidExploreSeed(value))),
    decades: dedupe((input.decades ?? []).filter((value) => isValidExploreDecade(value))),
  };
}

export function serializeExploreQuery(state: Partial<ExploreQueryState>): string {
  const normalized = normalizeExploreQuery(state);
  const params = new URLSearchParams();
  if (normalized.page !== DEFAULT_PAGE) {
    params.set('page', String(normalized.page));
  }
  if (normalized.sort !== DEFAULT_EXPLORE_SORT) {
    params.set('sort', normalized.sort);
  }
  for (const seed of normalized.seeds) {
    params.append('seed', seed);
  }
  for (const decade of normalized.decades) {
    params.append('decade', String(decade));
  }
  if (normalized.pageSize !== DEFAULT_PAGE_SIZE) {
    params.set('pageSize', String(normalized.pageSize));
  }
  return params.toString();
}

export function withExplorePage(state: ExploreQueryState, page: number): ExploreQueryState {
  return normalizeExploreQuery({ ...state, page });
}

export function withExploreSort(
  state: ExploreQueryState,
  sort: ExploreSort | string,
): ExploreQueryState {
  return {
    ...normalizeExploreQuery(state),
    page: DEFAULT_PAGE,
    sort: isExploreSort(sort) ? sort : DEFAULT_EXPLORE_SORT,
  };
}

export function withExploreFilters(
  state: ExploreQueryState,
  filters: { seeds?: readonly string[]; decades?: readonly number[] },
): ExploreQueryState {
  const normalized = normalizeExploreQuery(state);
  return normalizeExploreQuery({
    ...normalized,
    page: DEFAULT_PAGE,
    seeds: filters.seeds ? [...filters.seeds] : normalized.seeds,
    decades: filters.decades ? [...filters.decades] : normalized.decades,
  });
}

function copyState(state: ExploreQueryState): ExploreQueryState {
  return { ...state, seeds: [...state.seeds], decades: [...state.decades] };
}

function toggleValue<T>(values: readonly T[], value: T): T[] {
  return values.includes(value)
    ? values.filter((candidate) => candidate !== value)
    : [...values, value];
}

export function toggleExploreSeed(state: ExploreQueryState, seed: string): ExploreQueryState {
  if (!isValidExploreSeed(seed)) {
    return copyState(state);
  }
  const normalized = normalizeExploreQuery(state);
  return { ...normalized, page: DEFAULT_PAGE, seeds: toggleValue(normalized.seeds, seed) };
}

export function toggleExploreDecade(state: ExploreQueryState, decade: number): ExploreQueryState {
  if (!isValidExploreDecade(decade)) {
    return copyState(state);
  }
  const normalized = normalizeExploreQuery(state);
  return { ...normalized, page: DEFAULT_PAGE, decades: toggleValue(normalized.decades, decade) };
}
