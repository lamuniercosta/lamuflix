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

export interface ExploreCardProps {
  card: OutsideLibraryCard;
  error?: string;
  onChoice: (card: OutsideLibraryCard, choice: OutsideLibraryChoice) => void;
}

export default function ExploreCard({ card, error, onChoice }: ExploreCardProps) {
  const movieUrl = tmdbMoviePageUrl(card.tmdbId);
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
        </div>
        {error === undefined ? null : (
          <p className="outside-library-card-error" role="alert">
            {error}
          </p>
        )}
        {movieUrl === null ? null : (
          <a
            className="lamu-link"
            href={movieUrl}
            target="_blank"
            rel="noopener noreferrer"
            aria-label={`View ${card.title} on TMDB (opens in a new tab)`}
          >
            View on TMDB
          </a>
        )}
      </div>
    </li>
  );
}
