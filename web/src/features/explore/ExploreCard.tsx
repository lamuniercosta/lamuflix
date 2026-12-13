import type { OutsideLibraryCard, OutsideLibraryChoice } from './outsideLibraryApi';
import { tmdbMoviePageUrl, tmdbPosterUrl } from './outsideLibraryUrls';

const EXPLORE_CHOICE_CONTROLS = [
  { choice: 'liked', label: '👍 Liked it' },
  { choice: 'watched', label: '✓ Watched it' },
  { choice: 'notInterested', label: '✕ Not interested' },
] as const satisfies readonly { choice: OutsideLibraryChoice; label: string }[];

function ExplorePoster({ card }: { card: OutsideLibraryCard }) {
  const posterUrl = tmdbPosterUrl(card.posterPath);
  return posterUrl === null ? (
    <div className="outside-library-poster outside-library-poster-fallback">Poster unavailable</div>
  ) : (
    <img className="outside-library-poster" src={posterUrl} alt={`${card.title} poster`} />
  );
}

function ChoiceButtons({
  card,
  onChoice,
}: {
  card: OutsideLibraryCard;
  onChoice: (card: OutsideLibraryCard, choice: OutsideLibraryChoice) => void;
}) {
  return (
    <>
      {EXPLORE_CHOICE_CONTROLS.map((control) => (
        <button
          key={control.choice}
          type="button"
          className="outside-library-choice-button"
          aria-label={`${control.label} ${card.title}`}
          onClick={() => onChoice(card, control.choice)}
        >
          {control.label}
        </button>
      ))}
    </>
  );
}

function ExploreCardError({ error }: { error?: string }) {
  return error === undefined ? null : (
    <p className="outside-library-card-error" role="alert">
      {error}
    </p>
  );
}

function TmdbLink({ card }: { card: OutsideLibraryCard }) {
  const movieUrl = tmdbMoviePageUrl(card.tmdbId);
  return movieUrl === null ? null : (
    <a
      className="lamu-link"
      href={movieUrl}
      target="_blank"
      rel="noopener noreferrer"
      aria-label={`View ${card.title} on TMDB (opens in a new tab)`}
    >
      View on TMDB
    </a>
  );
}

export interface ExploreCardProps {
  card: OutsideLibraryCard;
  error?: string;
  variant?: 'grid' | 'list';
  onChoice: (card: OutsideLibraryCard, choice: OutsideLibraryChoice) => void;
}

export default function ExploreCard({ card, error, variant = 'grid', onChoice }: ExploreCardProps) {
  if (variant === 'list') {
    const posterUrl = tmdbPosterUrl(card.posterPath);
    return (
      <li className="movie-row">
        <div className="movie-row-poster">
          {posterUrl === null ? (
            <div className="outside-library-poster-fallback">Poster unavailable</div>
          ) : (
            <img src={posterUrl} alt={`${card.title} poster`} />
          )}
        </div>
        <h3 className="movie-row-title">{card.title}</h3>
        {card.releaseYear === null ? null : (
          <span className="movie-row-cell movie-row-year">{card.releaseYear}</span>
        )}
        <span className="movie-row-cell explore-row-reason">{card.reason}</span>
        <div className="movie-row-status outside-library-card-choices">
          <ChoiceButtons card={card} onChoice={onChoice} />
          <ExploreCardError error={error} />
        </div>
        <TmdbLink card={card} />
      </li>
    );
  }

  return (
    <li className="outside-library-card">
      <ExplorePoster card={card} />
      <div className="outside-library-card-body">
        <h3 className="outside-library-card-title">{card.title}</h3>
        {card.releaseYear === null ? null : (
          <p className="outside-library-card-year">{card.releaseYear}</p>
        )}
        <p className="outside-library-card-reason">{card.reason}</p>
        <div className="outside-library-card-choices">
          <ChoiceButtons card={card} onChoice={onChoice} />
        </div>
        <ExploreCardError error={error} />
        <TmdbLink card={card} />
      </div>
    </li>
  );
}
