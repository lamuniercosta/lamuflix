import { useId, useState } from 'react';
import type { OutsideLibraryResponse } from './outsideLibraryApi';
import '../library/filterPanel.css';
import './ExploreFilterRail.css';

type ExploreFacets = OutsideLibraryResponse['facets'];

export interface ExploreFilterRailProps {
  facets: ExploreFacets;
  selectedSeeds: readonly string[];
  selectedDecades: readonly number[];
  onToggleSeed: (key: string) => void;
  onToggleDecade: (decade: number) => void;
}

function GroupToggle({
  label,
  optionsId,
  open,
  onToggle,
}: {
  label: string;
  optionsId: string;
  open: boolean;
  onToggle: () => void;
}) {
  return (
    <button
      type="button"
      className="explore-filter-group-toggle"
      aria-expanded={open}
      aria-controls={optionsId}
      onClick={onToggle}
    >
      {label}
    </button>
  );
}

export default function ExploreFilterRail({
  facets,
  selectedSeeds,
  selectedDecades,
  onToggleSeed,
  onToggleDecade,
}: ExploreFilterRailProps) {
  const ids = useId();
  const seedsId = `${ids}-seeds`;
  const decadesId = `${ids}-decades`;
  const [seedsOpen, setSeedsOpen] = useState(true);
  const [decadesOpen, setDecadesOpen] = useState(true);
  const selectedSeedSet = new Set(selectedSeeds);
  const selectedDecadeSet = new Set(selectedDecades);

  return (
    <section className="lamu-filter-panel explore-filter-rail" aria-label="Filters">
      <fieldset className="lamu-filter-group">
        <legend className="lamu-filter-legend">
          <GroupToggle
            label="Because you liked"
            optionsId={seedsId}
            open={seedsOpen}
            onToggle={() => setSeedsOpen((open) => !open)}
          />
        </legend>
        <div id={seedsId} className="lamu-filter-options" hidden={!seedsOpen}>
          {facets.seeds.map((seed) => {
            const checked = selectedSeedSet.has(seed.key);
            return (
              <label
                key={seed.key}
                className={
                  checked ? 'lamu-filter-option lamu-filter-option-active' : 'lamu-filter-option'
                }
              >
                <input
                  type="checkbox"
                  className="sr-only"
                  checked={checked}
                  onChange={() => onToggleSeed(seed.key)}
                />
                <span className="lamu-filter-row-name">{seed.title}</span>
                <span className="lamu-filter-row-count" aria-hidden="true">
                  {seed.count}
                </span>
                <span className="sr-only">, {seed.count} picks</span>
              </label>
            );
          })}
        </div>
      </fieldset>

      <fieldset className="lamu-filter-group">
        <legend className="lamu-filter-legend">
          <GroupToggle
            label="Decade"
            optionsId={decadesId}
            open={decadesOpen}
            onToggle={() => setDecadesOpen((open) => !open)}
          />
        </legend>
        <div id={decadesId} className="lamu-filter-options" hidden={!decadesOpen}>
          {facets.decades.map((facet) => {
            const decade = Number(facet.decade);
            const checked = selectedDecadeSet.has(decade);
            return (
              <label
                key={decade}
                className={
                  checked ? 'lamu-filter-option lamu-filter-option-active' : 'lamu-filter-option'
                }
              >
                <input
                  type="checkbox"
                  className="sr-only"
                  checked={checked}
                  onChange={() => onToggleDecade(decade)}
                />
                <span className="lamu-filter-row-name">{decade}s</span>
                <span className="lamu-filter-row-count" aria-hidden="true">
                  {facet.count}
                </span>
                <span className="sr-only">, {facet.count} picks</span>
              </label>
            );
          })}
        </div>
      </fieldset>
    </section>
  );
}
