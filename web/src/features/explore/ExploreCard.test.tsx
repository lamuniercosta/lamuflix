import { fireEvent, render, screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import ExploreCard from './ExploreCard';
import type { OutsideLibraryCard } from './outsideLibraryApi';

const card: OutsideLibraryCard = {
  tmdbId: 945961,
  title: 'Outside Library Movie',
  releaseYear: 1995,
  posterPath: '/outside-library.jpg',
  reason: 'Recommended for Heat and Collateral',
  seeds: [{ key: 'movie:1', title: 'Heat' }],
};

describe('ExploreCard', () => {
  it('renders poster, title, year, reason, TMDB link and the three choices', () => {
    const onChoice = vi.fn();
    render(
      <ul>
        <ExploreCard card={card} onChoice={onChoice} />
      </ul>,
    );

    const item = screen.getByRole('listitem');
    expect(within(item).getByRole('heading', { level: 3 }).textContent).toBe(card.title);
    expect(within(item).getByText(card.reason)).toBeInTheDocument();
    expect(within(item).getByText('1995')).toBeInTheDocument();
    expect(within(item).getByRole('img')).toHaveAttribute(
      'src',
      'https://image.tmdb.org/t/p/w500/outside-library.jpg',
    );
    const link = within(item).getByRole('link', {
      name: 'View Outside Library Movie on TMDB (opens in a new tab)',
    });
    expect(link).toHaveAttribute('href', 'https://www.themoviedb.org/movie/945961');
    expect(link).toHaveAttribute('target', '_blank');
    expect(link).toHaveAttribute('rel', 'noopener noreferrer');
    expect(item.innerHTML).not.toContain('/movies/');

    fireEvent.click(within(item).getByRole('button', { name: `👍 Liked it ${card.title}` }));
    expect(onChoice).toHaveBeenCalledWith(card, 'liked');
    fireEvent.click(within(item).getByRole('button', { name: `✓ Watched it ${card.title}` }));
    expect(onChoice).toHaveBeenCalledWith(card, 'watched');
    fireEvent.click(within(item).getByRole('button', { name: `✕ Not interested ${card.title}` }));
    expect(onChoice).toHaveBeenCalledWith(card, 'notInterested');
  });

  it('renders nullable metadata with a poster fallback and no year', () => {
    render(
      <ul>
        <ExploreCard card={{ ...card, releaseYear: null, posterPath: null }} onChoice={vi.fn()} />
      </ul>,
    );

    const item = screen.getByRole('listitem');
    expect(within(item).queryByRole('img')).not.toBeInTheDocument();
    expect(within(item).getByText('Poster unavailable')).toBeInTheDocument();
    expect(within(item).queryByText('1995')).not.toBeInTheDocument();
  });

  it('renders the card error as an alert when present', () => {
    render(
      <ul>
        <ExploreCard card={card} error="Choice was not saved" onChoice={vi.fn()} />
      </ul>,
    );

    expect(screen.getByRole('alert')).toHaveTextContent('Choice was not saved');
  });
});
