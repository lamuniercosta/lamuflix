import './TmdbAttribution.css';

export const TMDB_NOTICE =
  'This application uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.';
export const TMDB_SITE_URL = 'https://www.themoviedb.org/';
export const TMDB_TERMS_URL = 'https://www.themoviedb.org/api-terms-of-use';

export default function TmdbAttribution() {
  return (
    <p className="tmdb-attribution">
      <a
        className="tmdb-attribution-logo-link"
        href={TMDB_SITE_URL}
        target="_blank"
        rel="noopener noreferrer"
        aria-label="TMDB website (opens in a new tab)"
      >
        <img className="tmdb-attribution-logo" src="/tmdb-logo.svg" alt="TMDB logo" />
      </a>
      <span className="tmdb-attribution-copy">
        <span>{TMDB_NOTICE}</span>{' '}
        <a className="lamu-link" href={TMDB_TERMS_URL}>
          TMDB API terms of use
        </a>
      </span>
    </p>
  );
}
