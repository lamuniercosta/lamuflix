import { useEffect, useId, useMemo, useRef, useState } from 'react';
import TmdbAttribution, { TMDB_TERMS_URL } from '../../ui/TmdbAttribution';
import {
  recordOutsideLibraryChoice,
  removeOutsideLibraryChoice,
  useOutsideLibraryRecommendations,
  type OutsideLibraryCard,
  type OutsideLibraryChoice,
} from './outsideLibraryApi';
import { tmdbMoviePageUrl, tmdbPosterUrl } from './outsideLibraryUrls';
import './OutsideLibrarySection.css';

export const OUTSIDE_LIBRARY_HEADING = 'Not in your library yet';
export { TMDB_TERMS_URL };

const NOTICE_DURATION_MS = 10_000;
const SAVE_ERROR = 'Choice was not saved';
const UNDO_FAILURE = 'Undo failed';

const CHOICE_CONTROLS = [
  { choice: 'liked', label: '👍 Liked it' },
  { choice: 'watched', label: '✓ Watched it' },
  { choice: 'notInterested', label: '✕ Not interested' },
] as const satisfies readonly { choice: OutsideLibraryChoice; label: string }[];

type Notice = {
  operationId: number;
  title: string;
  choice: OutsideLibraryChoice;
};

type ChoiceOperation = {
  sequence: number;
  tmdbId: number;
  card: OutsideLibraryCard;
  index: number;
  order: number[];
  putSettled: Promise<'saved' | 'failed'>;
  resolvePut: (result: 'saved' | 'failed') => void;
  undoRequested: boolean;
  deleteSettled: boolean;
};

type RestoredCard = {
  card: OutsideLibraryCard;
  index: number;
  order: number[];
  sequence: number;
};

function deferredResult<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

function withoutKey<T>(source: Record<number, T>, key: number): Record<number, T> {
  const next = { ...source };
  delete next[key];
  return next;
}

function withoutOwner(source: Record<number, number>, sequence: number): Record<number, number> {
  const next = { ...source };
  for (const id of Object.keys(next).map(Number)) {
    if (next[id] === sequence) {
      delete next[id];
    }
  }
  return next;
}

function noticeText(title: string, choice: OutsideLibraryChoice): string {
  if (choice === 'liked') {
    return `Marked ${title} as liked · Undo`;
  }
  if (choice === 'watched') {
    return `Marked ${title} as watched · Undo`;
  }
  return `Hidden ${title} · Undo`;
}

function idOf(card: OutsideLibraryCard): number {
  return Number(card.tmdbId);
}

function OutsideLibraryPoster({ card }: { card: OutsideLibraryCard }) {
  const posterUrl = tmdbPosterUrl(card.posterPath);
  return posterUrl === null ? (
    <div className="outside-library-poster outside-library-poster-fallback">Poster unavailable</div>
  ) : (
    <img className="outside-library-poster" src={posterUrl} alt={`${card.title} poster`} />
  );
}

interface OutsideLibraryCardViewProps {
  card: OutsideLibraryCard;
  error: string | undefined;
  onChoice: (card: OutsideLibraryCard, choice: OutsideLibraryChoice) => void;
}

function OutsideLibraryCardView({ card, error, onChoice }: OutsideLibraryCardViewProps) {
  const movieUrl = tmdbMoviePageUrl(card.tmdbId);
  return (
    <li className="outside-library-card">
      <OutsideLibraryPoster card={card} />
      <div className="outside-library-card-body">
        <h3 className="outside-library-card-title">{card.title}</h3>
        {card.releaseYear === null ? null : (
          <p className="outside-library-card-year">{card.releaseYear}</p>
        )}
        <p className="outside-library-card-reason">{card.reason}</p>
        <div className="outside-library-card-choices">
          {CHOICE_CONTROLS.map((control) => (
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

export default function OutsideLibrarySection() {
  const headingId = useId();
  const { data, isPending, isError, refetch } = useOutsideLibraryRecommendations();
  const [excluded, setExcluded] = useState<Record<number, number>>({});
  const [restored, setRestored] = useState<Record<number, RestoredCard>>({});
  const [cardErrors, setCardErrors] = useState<
    Record<number, { sequence: number; message: string }>
  >({});
  const [notice, setNotice] = useState<Notice | null>(null);
  const [announcement, setAnnouncement] = useState('');
  const operations = useRef(new Map<number, ChoiceOperation>());
  const queues = useRef(new Map<number, Promise<void>>());
  const serverIds = useRef<Set<number> | null>(null);
  const latestData = useRef<OutsideLibraryCard[] | null>(null);
  const refillOwners = useRef<Record<number, number>>({});
  const activeNotice = useRef<number | null>(null);
  const sequence = useRef(0);

  useEffect(() => {
    if (data === undefined) {
      return;
    }
    latestData.current = data;

    const incoming = new Set(data.map(idOf));
    if (serverIds.current === null) {
      serverIds.current = incoming;
      return;
    }

    const added = [...incoming].filter((id) => !serverIds.current?.has(id));
    serverIds.current = incoming;
    if (added.length === 0) {
      return;
    }

    const owner = [...operations.current.values()]
      .filter((operation) => operation.undoRequested)
      .sort((left, right) => right.sequence - left.sequence)[0];
    if (owner === undefined) {
      return;
    }

    if ([...operations.current.values()].some((candidate) => candidate.sequence > owner.sequence)) {
      owner.undoRequested = false;
      refillOwners.current = withoutOwner(refillOwners.current, owner.sequence);
      setExcluded((current) => withoutOwner(current, owner.sequence));
      return;
    }

    if (owner.deleteSettled) {
      setExcluded((current) => {
        const next = { ...current };
        for (const id of added) {
          if (id !== owner.tmdbId) {
            next[id] = owner.sequence;
          }
        }
        return next;
      });
      return;
    }

    const next = { ...refillOwners.current };
    for (const id of added) {
      if (id !== owner.tmdbId) {
        next[id] = owner.sequence;
      }
    }
    refillOwners.current = next;
  }, [data]);

  useEffect(() => {
    if (notice === null) {
      return;
    }
    const operationId = notice.operationId;
    const timer = setTimeout(() => {
      if (activeNotice.current === operationId) {
        activeNotice.current = null;
        setNotice((current) => (current?.operationId === operationId ? null : current));
      }
    }, NOTICE_DURATION_MS);
    return () => clearTimeout(timer);
  }, [notice]);

  const cards = useMemo(() => {
    const source = data ?? [];
    const blocked = new Set(Object.keys(excluded).map(Number));
    for (const id of Object.keys(restored).map(Number)) {
      blocked.add(id);
    }
    const visible = source.filter((card) => !blocked.has(idOf(card)));
    const insertions = Object.values(restored).sort((left, right) => left.index - right.index);
    const order = insertions[0]?.order;
    if (order !== undefined) {
      const rank = new Map(order.map((id, position) => [id, position]));
      visible.sort(
        (left, right) =>
          (rank.get(idOf(left)) ?? Number.MAX_SAFE_INTEGER) -
          (rank.get(idOf(right)) ?? Number.MAX_SAFE_INTEGER),
      );
    }
    for (const insertion of insertions) {
      if (!excluded[idOf(insertion.card)]) {
        visible.splice(Math.min(insertion.index, visible.length), 0, insertion.card);
      }
    }
    return visible;
  }, [data, excluded, restored]);

  function enqueue(tmdbId: number, task: () => Promise<void>): Promise<void> {
    const previous = queues.current.get(tmdbId) ?? Promise.resolve();
    const next = previous.catch(() => undefined).then(task);
    queues.current.set(tmdbId, next);
    return next;
  }

  function handleChoice(card: OutsideLibraryCard, choice: OutsideLibraryChoice) {
    const operationId = ++sequence.current;
    const put = deferredResult<'saved' | 'failed'>();
    const tmdbId = idOf(card);
    const index = cards.findIndex((candidate) => idOf(candidate) === tmdbId);
    const operation: ChoiceOperation = {
      sequence: operationId,
      tmdbId,
      card,
      index: index < 0 ? 0 : index,
      order: cards.map(idOf),
      putSettled: put.promise,
      resolvePut: put.resolve,
      undoRequested: false,
      deleteSettled: false,
    };
    operations.current.set(tmdbId, operation);

    setExcluded((current) => ({ ...current, [tmdbId]: operationId }));
    setRestored((current) => withoutKey(current, tmdbId));
    setCardErrors((current) => withoutKey(current, tmdbId));
    setAnnouncement('');
    activeNotice.current = operationId;
    setNotice({ operationId, title: card.title, choice });

    void enqueue(tmdbId, async () => {
      try {
        await recordOutsideLibraryChoice(tmdbId, choice);
        put.resolve('saved');
        if (operations.current.get(tmdbId)?.sequence !== operationId) {
          return;
        }
        await refetch();
      } catch {
        put.resolve('failed');
        setCardErrors((current) =>
          current[tmdbId]?.sequence > operationId
            ? current
            : { ...current, [tmdbId]: { sequence: operationId, message: SAVE_ERROR } },
        );
        setExcluded((current) =>
          current[tmdbId] === operationId ? withoutKey(current, tmdbId) : current,
        );
        setNotice((current) => {
          if (current?.operationId !== operationId) {
            return current;
          }
          if (activeNotice.current === operationId) {
            activeNotice.current = null;
          }
          return null;
        });
      }
    });
  }

  function handleUndo() {
    const current = notice;
    if (current === null || activeNotice.current !== current.operationId) {
      return;
    }
    const operation = [...operations.current.values()].find(
      (candidate) => candidate.sequence === current.operationId,
    );
    if (operation === undefined || operation.sequence !== current.operationId) {
      return;
    }

    activeNotice.current = null;
    setNotice(null);
    operation.undoRequested = true;
    setExcluded((state) => withoutKey(state, operation.tmdbId));
    setRestored((state) => ({
      ...state,
      [operation.tmdbId]: {
        card: operation.card,
        index: operation.index,
        order: operation.order,
        sequence: operation.sequence,
      },
    }));

    void enqueue(operation.tmdbId, async () => {
      const outcome = await operation.putSettled;
      if (
        outcome !== 'saved' ||
        operations.current.get(operation.tmdbId)?.sequence !== operation.sequence
      ) {
        return;
      }

      try {
        await removeOutsideLibraryChoice(operation.tmdbId);
        operation.deleteSettled = true;
        const superseded = [...operations.current.values()].some(
          (candidate) => candidate.sequence > operation.sequence,
        );
        if (superseded) {
          await refetch();
          return;
        }
        const originalIds = new Set(operation.order);
        const observed = (latestData.current ?? [])
          .map(idOf)
          .filter((id) => id !== operation.tmdbId && !originalIds.has(id));
        const tracked = Object.entries(refillOwners.current)
          .filter(([, owner]) => owner === operation.sequence)
          .map(([id]) => Number(id));
        const refills = [...new Set([...observed, ...tracked])];
        if (refills.length > 0) {
          setExcluded((state) => {
            const next = { ...state };
            for (const id of refills) {
              next[id] = operation.sequence;
            }
            return next;
          });
        }
        await refetch();
      } catch {
        if (operations.current.get(operation.tmdbId)?.sequence !== operation.sequence) {
          return;
        }
        setRestored((state) => withoutKey(state, operation.tmdbId));
        setExcluded((state) => ({ ...state, [operation.tmdbId]: operation.sequence }));
        setAnnouncement(UNDO_FAILURE);
      }
    });
  }

  if (isPending || data === undefined || (isError && data.length === 0)) {
    return null;
  }
  if (cards.length === 0 && notice === null) {
    return null;
  }

  return (
    <section className="outside-library-section" aria-labelledby={headingId}>
      <div className="outside-library-header">
        <h2 id={headingId} className="outside-library-heading">
          {OUTSIDE_LIBRARY_HEADING}
        </h2>
        <div className="outside-library-credit">
          <TmdbAttribution />
        </div>
      </div>
      {notice === null ? null : (
        <div className="outside-library-notice" role="status" aria-live="polite">
          <span className="outside-library-notice-text">
            {noticeText(notice.title, notice.choice)}
          </span>
          <button type="button" className="outside-library-undo" onClick={handleUndo}>
            Undo
          </button>
        </div>
      )}
      <p className="sr-only" role="status" aria-live="polite">
        {announcement}
      </p>
      {cards.length === 0 ? null : (
        <ul className="outside-library-cards">
          {cards.map((card) => (
            <OutsideLibraryCardView
              key={card.tmdbId}
              card={card}
              error={cardErrors[idOf(card)]?.message}
              onChoice={handleChoice}
            />
          ))}
        </ul>
      )}
    </section>
  );
}
