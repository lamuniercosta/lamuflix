import {
  useEffect,
  useId,
  useRef,
  type KeyboardEvent as ReactKeyboardEvent,
  type PointerEvent as ReactPointerEvent,
} from 'react';
import { FIND_SUBTITLES_CLOSE_LABEL, FIND_SUBTITLES_COPY } from './SubtitlesTab';

export const FIND_SUBTITLES_RESULTS_LABEL = 'Subtitle results';

/**
 * FR-010: the popup title is `Find subtitles · <title> (<year>)`. The year is optional only so
 * a movie without a known release year still gets a title instead of a dangling parenthesis.
 */
function findSubtitlesTitle(title: string, year?: number | string | null): string {
  const releaseYear = year === undefined || year === null ? '' : String(year).trim();
  return releaseYear === ''
    ? `${FIND_SUBTITLES_COPY} · ${title}`
    : `${FIND_SUBTITLES_COPY} · ${title} (${releaseYear})`;
}

const FOCUSABLE_SELECTOR =
  'button, input, select, textarea, a[href], [tabindex]:not([tabindex="-1"])';

export interface FindSubtitlesDialogProps {
  title: string;
  /** Movie release year for the FR-010 title. Supplied by the player movie context. */
  year?: number | string | null;
  /** True when the player is narrower than ~36rem, which makes the dialog fill the player. */
  narrowPlayer?: boolean;
  onDismiss: () => void;
}

/**
 * The in-player Find subtitles modal shell (FR-009–FR-013).
 *
 * It renders inside the player boundary so it shows in fullscreen, owns focus containment and
 * player-hotkey arbitration while open, and runs one common dismiss path for its close button,
 * Escape and an outside click. Phase 4 ships structure, dismissal, focus and hotkey arbitration
 * only: search, results, download and the search-generation guard arrive with US3/US4.
 */
export default function FindSubtitlesDialog({
  title,
  year,
  narrowPlayer = false,
  onDismiss,
}: FindSubtitlesDialogProps) {
  const titleId = useId();
  const dialogRef = useRef<HTMLDivElement | null>(null);

  /**
   * Modal precedence (FR-011, ADR 0058): the capture listener takes Escape before any player
   * handler runs, so a page-delivered Escape closes only this dialog and never requests a
   * fullscreen exit. It is registered only while the dialog is mounted, so dismissal,
   * detachment and focus return happen once.
   */
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      event.preventDefault();
      event.stopPropagation();
      onDismiss();
    };
    document.addEventListener('keydown', onKeyDown, true);
    return () => document.removeEventListener('keydown', onKeyDown, true);
  }, [onDismiss]);

  useEffect(() => {
    dialogRef.current?.focus();
  }, []);

  const focusableItems = (): HTMLElement[] =>
    Array.from(dialogRef.current?.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTOR) ?? []);

  /** Focus containment (FR-013): Tab and Shift+Tab cycle inside the dialog, never out of it. */
  const handleDialogKeyDown = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    if (event.key !== 'Tab') return;
    const items = focusableItems();
    event.preventDefault();
    if (items.length === 0) return;
    const current = items.indexOf(document.activeElement as HTMLElement);
    const step = event.shiftKey ? -1 : 1;
    const next =
      current === -1
        ? event.shiftKey
          ? items.length - 1
          : 0
        : (current + step + items.length) % items.length;
    items[next]?.focus();
  };

  /**
   * Pointer isolation (FR-011): the backdrop consumes its dismissing pointer interaction, so the
   * pause and seek handling underneath never receives it.
   */
  const handleBackdropPointer = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (event.target !== event.currentTarget) return;
    event.preventDefault();
    event.stopPropagation();
    onDismiss();
  };

  return (
    <div
      className="find-subtitles-backdrop"
      data-find-backdrop=""
      onPointerDown={handleBackdropPointer}
      onClick={(event) => {
        if (event.target === event.currentTarget) event.stopPropagation();
      }}
    >
      <div
        ref={dialogRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        tabIndex={-1}
        className="find-subtitles-dialog"
        data-find-dialog-layout="in-player"
        data-find-dialog-size={narrowPlayer ? 'narrow' : 'standard'}
        onKeyDown={handleDialogKeyDown}
      >
        <div className="find-subtitles-header">
          <h2 className="find-subtitles-title" id={titleId}>
            {findSubtitlesTitle(title, year)}
          </h2>
          <button
            type="button"
            className="find-subtitles-close"
            aria-label={FIND_SUBTITLES_CLOSE_LABEL}
            onClick={onDismiss}
          >
            <span aria-hidden="true">×</span>
          </button>
        </div>
        <div className="find-subtitles-results" aria-label={FIND_SUBTITLES_RESULTS_LABEL} />
      </div>
    </div>
  );
}
