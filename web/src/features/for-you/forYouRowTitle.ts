import type { components } from '../../api/types';

type RecommendationRow = components['schemas']['RecommendationRowDto'];

export const GENRE_PLURALS: Readonly<Record<string, string>> = {
  Comedy: 'Comedies',
  Romance: 'Romances',
  Fantasy: 'Fantasies',
  History: 'Histories',
  Documentary: 'Documentaries',
  Family: 'Families',
  Mystery: 'Mysteries',
};

function genrePlural(name: string): string {
  return GENRE_PLURALS[name] ?? `${name}s`;
}

type RowKind = RecommendationRow['kind'];
type RowTitleFactory = (subjectName: string, subjectId: string | number) => string;

const ROW_TITLE_FACTORIES: Record<RowKind, RowTitleFactory> = {
  series: () => 'Next in a series',
  becauseYouLiked: (name) => `Because you liked ${name}`,
  recent: () => 'Recently added',
  short: () => 'Under 100 minutes',
  genreToWatch: (name) => `${genrePlural(name)} to watch`,
  highlyRated: () => 'Highly rated, not seen yet',
  romcomsLoved: () => 'Rom-coms you loved',
  genreLoved: (name) => `${genrePlural(name)} you loved`,
  director: (name) => `More from ${name}`,
  actor: (name) => `${name} films`,
  highestRated: () => 'Your highest rated',
  decadeLoved: (_name, id) => `${id}s favourites`,
};

export function formatRowTitle(row: Pick<RecommendationRow, 'kind' | 'subject'>): string {
  return ROW_TITLE_FACTORIES[row.kind](row.subject?.name ?? '', row.subject?.id ?? '');
}
