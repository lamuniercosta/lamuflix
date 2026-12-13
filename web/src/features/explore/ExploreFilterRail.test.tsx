import { fireEvent, render, screen, within } from '@testing-library/react';
import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';
import ExploreFilterRail from './ExploreFilterRail';
import type { OutsideLibraryResponse } from './outsideLibraryApi';

const facets: OutsideLibraryResponse['facets'] = {
  seeds: [
    { key: 'movie:945961', title: 'Heat', count: 3 },
    { key: 'tmdb:603', title: 'The Matrix', count: 2 },
  ],
  decades: [
    { decade: 1990, count: 5 },
    { decade: 2000, count: 4 },
  ],
};

function StatefulRail({ onToggleSeed, onToggleDecade }: StatefulRailProps) {
  const [seeds, setSeeds] = useState<string[]>([]);
  const [decades, setDecades] = useState<number[]>([]);
  return (
    <>
      <ExploreFilterRail
        facets={facets}
        selectedSeeds={seeds}
        selectedDecades={decades}
        onToggleSeed={(key) => {
          onToggleSeed?.(key);
          setSeeds((current) =>
            current.includes(key) ? current.filter((value) => value !== key) : [...current, key],
          );
        }}
        onToggleDecade={(decade) => {
          onToggleDecade?.(decade);
          setDecades((current) =>
            current.includes(decade)
              ? current.filter((value) => value !== decade)
              : [...current, decade],
          );
        }}
      />
      <output data-testid="selection">{JSON.stringify({ seeds, decades })}</output>
    </>
  );
}

interface StatefulRailProps {
  onToggleSeed?: (key: string) => void;
  onToggleDecade?: (decade: number) => void;
}

describe('ExploreFilterRail', () => {
  it('renders Because you liked and Decade checkbox lists with facet counts', () => {
    render(<StatefulRail />);

    const liked = screen.getByRole('group', { name: 'Because you liked' });
    const decade = screen.getByRole('group', { name: 'Decade' });

    expect(within(liked).getByRole('checkbox', { name: /Heat/ })).not.toBeChecked();
    expect(within(liked).getByRole('checkbox', { name: /The Matrix/ })).not.toBeChecked();
    expect(within(liked).getByText('3')).toBeInTheDocument();
    expect(within(liked).getByText('2')).toBeInTheDocument();

    expect(within(decade).getByRole('checkbox', { name: /1990s/ })).not.toBeChecked();
    expect(within(decade).getByRole('checkbox', { name: /2000s/ })).not.toBeChecked();
    expect(within(decade).getByText('5')).toBeInTheDocument();
    expect(within(decade).getByText('4')).toBeInTheDocument();
  });

  it('collapses and expands each group independently', () => {
    render(<StatefulRail />);

    const likedToggle = screen.getByRole('button', { name: 'Because you liked' });
    const decadeToggle = screen.getByRole('button', { name: 'Decade' });
    expect(likedToggle).toHaveAttribute('aria-expanded', 'true');
    expect(decadeToggle).toHaveAttribute('aria-expanded', 'true');

    fireEvent.click(likedToggle);
    expect(likedToggle).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByRole('checkbox', { name: /Heat/ })).not.toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: /1990s/ })).toBeInTheDocument();

    fireEvent.click(likedToggle);
    expect(likedToggle).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByRole('checkbox', { name: /Heat/ })).toBeInTheDocument();
  });

  it('sends two ticked seeds together and ANDs a ticked decade across groups', () => {
    const onToggleSeed = vi.fn();
    const onToggleDecade = vi.fn();
    render(<StatefulRail onToggleSeed={onToggleSeed} onToggleDecade={onToggleDecade} />);

    fireEvent.click(screen.getByRole('checkbox', { name: /Heat/ }));
    fireEvent.click(screen.getByRole('checkbox', { name: /The Matrix/ }));
    fireEvent.click(screen.getByRole('checkbox', { name: /1990s/ }));

    expect(onToggleSeed.mock.calls).toEqual([['movie:945961'], ['tmdb:603']]);
    expect(onToggleDecade.mock.calls).toEqual([[1990]]);
    expect(screen.getByTestId('selection')).toHaveTextContent(
      JSON.stringify({ seeds: ['movie:945961', 'tmdb:603'], decades: [1990] }),
    );
    expect(screen.getByRole('checkbox', { name: /Heat/ })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: /The Matrix/ })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: /1990s/ })).toBeChecked();
  });

  it('reflects selected seeds and decades passed in as props', () => {
    render(
      <ExploreFilterRail
        facets={facets}
        selectedSeeds={['tmdb:603']}
        selectedDecades={[2000]}
        onToggleSeed={() => undefined}
        onToggleDecade={() => undefined}
      />,
    );

    expect(screen.getByRole('checkbox', { name: /The Matrix/ })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: /Heat/ })).not.toBeChecked();
    expect(screen.getByRole('checkbox', { name: /2000s/ })).toBeChecked();
    expect(screen.getByRole('checkbox', { name: /1990s/ })).not.toBeChecked();
  });
});
