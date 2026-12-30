import { useEffect, useMemo, useRef, useState } from 'react';
import {
  recordOutsideLibraryChoice,
  removeOutsideLibraryChoice,
  type OutsideLibraryCard,
  type OutsideLibraryChoice,
} from './outsideLibraryApi';

const NOTICE_DURATION_MS = 10_000;
const SAVE_ERROR = 'Choice was not saved';
const UNDO_FAILURE = 'Undo failed';

export interface ExploreChoiceNotice {
  title: string;
  choice: OutsideLibraryChoice;
  text: string;
}

export interface UseExploreChoicesOptions {
  sourceCards: readonly OutsideLibraryCard[];
  incomingCards?: readonly OutsideLibraryCard[] | null;
  resetKey?: string | null;
  refetchCurrentPage: () => Promise<void>;
}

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

function withOwnerSequence(
  source: Record<number, number>,
  ids: Iterable<number>,
  sequence: number,
  exceptId?: number,
): Record<number, number> {
  const next = { ...source };
  for (const id of ids) {
    if (id !== exceptId) {
      next[id] = sequence;
    }
  }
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

export default function useExploreChoices({
  sourceCards,
  incomingCards,
  resetKey,
  refetchCurrentPage,
}: UseExploreChoicesOptions) {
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
  const previousResetKey = useRef<string | null>(null);
  const mounted = useRef(true);

  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  useEffect(() => {
    if (resetKey === null || resetKey === undefined) {
      return;
    }
    if (previousResetKey.current === null) {
      previousResetKey.current = resetKey;
      return;
    }
    if (previousResetKey.current === resetKey) {
      return;
    }
    previousResetKey.current = resetKey;
    operations.current.clear();
    serverIds.current = null;
    refillOwners.current = {};
    activeNotice.current = null;
    setExcluded({});
    setRestored({});
    setCardErrors({});
    setNotice(null);
    setAnnouncement('');
  }, [resetKey]);

  useEffect(() => {
    if (incomingCards === null || incomingCards === undefined) {
      return;
    }
    latestData.current = [...incomingCards];

    const incoming = new Set(incomingCards.map(idOf));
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
      setExcluded((current) => withOwnerSequence(current, added, owner.sequence, owner.tmdbId));
      return;
    }

    refillOwners.current = withOwnerSequence(
      refillOwners.current,
      added,
      owner.sequence,
      owner.tmdbId,
    );
  }, [incomingCards]);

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
    const blocked = new Set(Object.keys(excluded).map(Number));
    for (const id of Object.keys(restored).map(Number)) {
      blocked.add(id);
    }
    const visible = sourceCards.filter((card) => !blocked.has(idOf(card)));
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
  }, [sourceCards, excluded, restored]);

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
        if (!mounted.current || operations.current.get(tmdbId)?.sequence !== operationId) {
          return;
        }
        await refetchCurrentPage();
      } catch {
        put.resolve('failed');
        if (!mounted.current) {
          return;
        }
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
        !mounted.current ||
        outcome !== 'saved' ||
        operations.current.get(operation.tmdbId)?.sequence !== operation.sequence
      ) {
        return;
      }

      try {
        await removeOutsideLibraryChoice(operation.tmdbId);
        operation.deleteSettled = true;
        if (!mounted.current) {
          return;
        }
        const superseded = [...operations.current.values()].some(
          (candidate) => candidate.sequence > operation.sequence,
        );
        if (superseded) {
          await refetchCurrentPage();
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
          setExcluded((state) => withOwnerSequence(state, refills, operation.sequence));
        }
        await refetchCurrentPage();
      } catch {
        if (
          !mounted.current ||
          operations.current.get(operation.tmdbId)?.sequence !== operation.sequence
        ) {
          return;
        }
        setRestored((state) => withoutKey(state, operation.tmdbId));
        setExcluded((state) => ({ ...state, [operation.tmdbId]: operation.sequence }));
        setAnnouncement(UNDO_FAILURE);
      }
    });
  }

  const visibleNotice: ExploreChoiceNotice | null =
    notice === null
      ? null
      : {
          title: notice.title,
          choice: notice.choice,
          text: noticeText(notice.title, notice.choice),
        };

  return {
    cards,
    notice: visibleNotice,
    announcement,
    errorForCard: (tmdbId: number) => cardErrors[tmdbId]?.message,
    handleChoice,
    handleUndo,
  };
}
