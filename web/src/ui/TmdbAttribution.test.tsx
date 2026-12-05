import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import TmdbAttribution from './TmdbAttribution';

describe('TmdbAttribution', () => {
  it('renders the exact notice, logo alt text, and link destinations', () => {
    // arrange
    // act
    render(<TmdbAttribution />);

    // assert
    expect(
      screen.getByText(
        'This application uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'TMDB logo' })).toHaveAttribute('src', '/tmdb-logo.svg');
    expect(screen.getByRole('link', { name: 'TMDB website (opens in a new tab)' })).toHaveAttribute(
      'href',
      'https://www.themoviedb.org/',
    );
    expect(screen.getByRole('link', { name: 'TMDB API terms of use' })).toHaveAttribute(
      'href',
      'https://www.themoviedb.org/api-terms-of-use',
    );
  });
});
