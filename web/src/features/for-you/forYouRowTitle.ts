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

export function formatRowTitle(row: Pick<RecommendationRow, 'kind' | 'subject'>): string {
  const subjectName = row.subject?.name ?? '';
  switch (row.kind) {
    case 'series':
      return 'Next in a series';
    case 'becauseYouLiked':
      return `Because you liked ${subjectName}`;
    case 'recent':
      return 'Recently added';
    case 'short':
      return 'Under 100 minutes';
    case 'genreToWatch':
      return `${genrePlural(subjectName)} to watch`;
    case 'highlyRated':
      return 'Highly rated, not seen yet';
    case 'romcomsLoved':
      return 'Rom-coms you loved';
    case 'genreLoved':
      return `${genrePlural(subjectName)} you loved`;
    case 'director':
      return `More from ${subjectName}`;
    case 'actor':
      return `${subjectName} films`;
    case 'highestRated':
      return 'Your highest rated';
    case 'decadeLoved':
      return `${row.subject?.id ?? ''}s favourites`;
  }
}
