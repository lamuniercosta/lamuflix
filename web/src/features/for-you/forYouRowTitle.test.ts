import { describe, expect, it } from 'vitest';
import type { components } from '../../api/types';
import { GENRE_PLURALS, formatRowTitle } from './forYouRowTitle';

type RecommendationRow = components['schemas']['RecommendationRowDto'];
type RowKind = RecommendationRow['kind'];
type RowSubject = components['schemas']['RecommendationRowSubjectDto'];

function makeRow(kind: RowKind, subject: RowSubject | null = null): RecommendationRow {
  return {
    key: `row-${kind}`,
    kind,
    rewatch: false,
    subject,
    seeAll: null,
    items: [],
  };
}

describe('formatRowTitle', () => {
  it('maps every kind without a subject', () => {
    // arrange / act / assert
    expect(formatRowTitle(makeRow('series'))).toBe('Next in a series');
    expect(formatRowTitle(makeRow('recent'))).toBe('Recently added');
    expect(formatRowTitle(makeRow('short'))).toBe('Under 100 minutes');
    expect(formatRowTitle(makeRow('highlyRated'))).toBe('Highly rated, not seen yet');
    expect(formatRowTitle(makeRow('romcomsLoved'))).toBe('Rom-coms you loved');
    expect(formatRowTitle(makeRow('highestRated'))).toBe('Your highest rated');
  });

  it('fills subject.name for becauseYouLiked', () => {
    // arrange
    const row = makeRow('becauseYouLiked', { id: 7, name: 'Alien' });

    // act / assert
    expect(formatRowTitle(row)).toBe('Because you liked Alien');
  });

  it('fills subject.name for director', () => {
    // arrange
    const row = makeRow('director', { id: 11, name: 'Ridley Scott' });

    // act / assert
    expect(formatRowTitle(row)).toBe('More from Ridley Scott');
  });

  it('fills subject.name for actor', () => {
    // arrange
    const row = makeRow('actor', { id: 12, name: 'Timothée Chalamet' });

    // act / assert
    expect(formatRowTitle(row)).toBe('Timothée Chalamet films');
  });

  it('fills subject.id for decadeLoved', () => {
    // arrange
    const row = makeRow('decadeLoved', { id: 1980, name: 'Eighties' });

    // act / assert
    expect(formatRowTitle(row)).toBe('1980s favourites');
  });

  it('uses the mapped plural for genreToWatch', () => {
    // arrange
    const row = makeRow('genreToWatch', { id: 2, name: 'Comedy' });

    // act / assert
    expect(formatRowTitle(row)).toBe('Comedies to watch');
  });

  it('uses the mapped plural for genreLoved', () => {
    // arrange
    const row = makeRow('genreLoved', { id: 3, name: 'Romance' });

    // act / assert
    expect(formatRowTitle(row)).toBe('Romances you loved');
  });

  it('falls back to the name plus s for an unmapped genreToWatch subject', () => {
    // arrange
    const row = makeRow('genreToWatch', { id: 99, name: 'Neo-Western' });

    // act / assert
    expect(formatRowTitle(row)).toBe('Neo-Westerns to watch');
  });

  it('falls back to the name plus s for an unmapped genreLoved subject', () => {
    // arrange
    const row = makeRow('genreLoved', { id: 98, name: 'Neo-Western' });

    // act / assert
    expect(formatRowTitle(row)).toBe('Neo-Westerns you loved');
  });

  it('renders a long subject.name untruncated', () => {
    // arrange
    const longName = 'A Very Long Indeed Director Name That Keeps Going And Going';
    const row = makeRow('director', { id: 21, name: longName });

    // act / assert
    expect(formatRowTitle(row)).toBe(`More from ${longName}`);
    expect(formatRowTitle(row)).not.toContain('…');
    expect(formatRowTitle(row)).not.toContain('...');
  });

  it('exposes one GENRE_PLURALS map with the assumed entries', () => {
    // arrange / act / assert
    expect(GENRE_PLURALS.Comedy).toBe('Comedies');
    expect(GENRE_PLURALS.Romance).toBe('Romances');
  });
});
