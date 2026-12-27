import { useMemo, type MouseEvent } from 'react';
import { ArrowLeftIcon } from '../../ui/icons';
import { parseFilterQuery } from '../library/filterQuery';
import { backLinkLabel } from './movieDetailsLabels';
import { useGenresLookup, usePeopleByIds } from './movieDetailsQueries';

type DetailsBackLinkProps = {
  href: string;
  onClick: (event: MouseEvent<HTMLAnchorElement>) => void;
};

function actorIdsInHref(href: string): string[] {
  const index = href.indexOf('?');
  const search = index === -1 ? '' : href.slice(index);
  return parseFilterQuery(search).actorIds.map(String);
}

export default function DetailsBackLink({ href, onClick }: DetailsBackLinkProps) {
  const genres = useGenresLookup();
  const actorIds = useMemo(() => actorIdsInHref(href), [href]);
  const people = usePeopleByIds(actorIds);
  const label = backLinkLabel(href, {
    genres: genres.data ?? [],
    people: people.data ?? [],
  });

  return (
    <p className="details-back">
      <a className="lamu-link details-back-link" href={href} onClick={onClick}>
        <ArrowLeftIcon size={16} />
        {label}
      </a>
    </p>
  );
}
