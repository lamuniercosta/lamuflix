import {
  useEffect,
  useId,
  useRef,
  useState,
  type KeyboardEvent as ReactKeyboardEvent,
  type PointerEvent as ReactPointerEvent,
} from 'react';
import {
  SUBTITLE_ADD_LANGUAGE_LABEL,
  SUBTITLE_BATCH_DONE_COPY,
  SUBTITLE_BATCH_EXPIRED_COPY,
  SUBTITLE_BATCH_FAILED_COPY,
  SUBTITLE_BATCH_WAITING_COPY,
  SUBTITLE_CHOOSE_LANGUAGE_COPY,
  SUBTITLE_LANGUAGE_LABEL,
  SUBTITLE_NO_RESULTS_COPY,
  SUBTITLE_PROVIDER_FAILURE_COPY,
  SUBTITLE_PROVIDER_SUMMARY_LABEL,
  SUBTITLE_QUOTA_REACHED_COPY,
  SUBTITLE_QUOTA_UNAVAILABLE_COPY,
  SUBTITLE_READ_ONLY_COPY,
  SUBTITLE_RETRY_COPY,
  SUBTITLE_SEARCH_FAILURE_COPY,
  SUBTITLE_SEARCH_INCOMPLETE_COPY,
  SUBTITLE_SEARCH_RATE_LIMITED_COPY,
  SUBTITLE_INVALID_REQUEST_COPY,
  SUBTITLE_PROVIDER_TIMEOUT_COPY,
  SUBTITLE_STALE_CANDIDATE_COPY,
  subtitleGroupHeading,
  subtitleProviderOutcomeCopy,
  subtitleQuotaReachedResetCopy,
  subtitleRetryLanguageLabel,
  subtitleSelectCandidateLabel,
  subtitleSelectedCountCopy,
  subtitleSelectedSpendCopy,
} from './subtitleCopy';
import {
  formatCount,
  formatMatchPercent,
  formatResetTime,
  numericValue,
  type SubtitleCandidate,
  type SubtitleProblem,
  type SubtitleQuota,
} from './subtitleAcquisition';
import type {
  SubtitleAcquisition,
  SubtitleBatchRow,
  SubtitleProviderSummary,
  SubtitleSearchGroup,
} from './useSubtitleAcquisition';
import type { SubtitlePlayback, SubtitleTrack } from './useSubtitlePlayback';
import { FIND_SUBTITLES_CLOSE_LABEL, FIND_SUBTITLES_COPY } from './SubtitlesTab';

export const FIND_SUBTITLES_RESULTS_LABEL = 'Subtitle results';
/** FR-017 column headings. */
const FIND_SUBTITLES_COLUMNS = [
  { key: 'tick', label: 'Tick' },
  { key: 'release', label: 'Release' },
  { key: 'match', label: 'Match' },
  { key: 'downloads', label: 'Downloads' },
  { key: 'provider', label: 'Provider' },
] as const;
/** FR-017: the hash-match mark inside the Match cell. */
export const EXACT_FILE_COPY = 'Exact file';
/** FR-019: the in-row reason for a result this movie already has. */
export const ON_THIS_MOVIE_COPY = 'On this movie';
/** FR-019: the in-row reason for a provider with no downloads left. */
export const OUT_OF_QUOTA_COPY = 'Out of quota';
/** FR-021: opens the per-provider list. */
export const DETAILS_LABEL = 'Details';
/** FR-022: the submit label for a single ticked row, which also starts playback. */
export const DOWNLOAD_AND_PLAY_COPY = 'Download and play';
/** FR-022: the submit label for more than one row is `Download n`. */
export const DOWNLOAD_COUNT_PREFIX = 'Download';
/** FR-023: the unit of the batch progress line. */
export const BATCH_PROGRESS_UNIT = 'downloaded';

/** FR-023: the reason copy a failed row carries, with no provider detail leaked. */
const DOWNLOAD_REASON_COPY: Record<string, string> = {
  read_only_library: SUBTITLE_READ_ONLY_COPY,
  provider_timeout: SUBTITLE_PROVIDER_TIMEOUT_COPY,
  invalid_request: SUBTITLE_INVALID_REQUEST_COPY,
  search_rate_limited: SUBTITLE_SEARCH_RATE_LIMITED_COPY,
};

function downloadReasonCopy(problem: SubtitleProblem): string {
  if (problem.reason === 'stale_candidate') return SUBTITLE_STALE_CANDIDATE_COPY;
  if (problem.reason === 'download_quota_exhausted') {
    const localReset = formatResetTime(problem.quota?.resetAtUtc ?? null);
    return localReset ? subtitleQuotaReachedResetCopy(localReset) : SUBTITLE_QUOTA_REACHED_COPY;
  }
  return (problem.reason && DOWNLOAD_REASON_COPY[problem.reason]) || SUBTITLE_PROVIDER_FAILURE_COPY;
}

/** FR-023: waiting, done, failed with its reason, or an expiry stating itself. */
function batchRowCopy(row: SubtitleBatchRow): string {
  switch (row.status) {
    case 'waiting':
      return SUBTITLE_BATCH_WAITING_COPY;
    case 'done':
      return SUBTITLE_BATCH_DONE_COPY;
    case 'expired':
      return SUBTITLE_BATCH_EXPIRED_COPY;
    case 'failed':
      return row.problem
        ? `${SUBTITLE_BATCH_FAILED_COPY}: ${downloadReasonCopy(row.problem)}`
        : SUBTITLE_BATCH_FAILED_COPY;
  }
}

function outOfQuotaResetCopy(localReset: string): string {
  return `${OUT_OF_QUOTA_COPY}. Resets at ${localReset}.`;
}

/** FR-017: the Downloads cell in compact form (`1.2k`), probe-stable across locales. */
function formatCompactCount(value: number | string | null | undefined): string {
  const parsed = numericValue(value);
  if (parsed === null) return '—';
  if (Math.abs(parsed) < 1000) return String(parsed);
  const thousands = parsed / 1000;
  return `${Number.isInteger(thousands) ? String(thousands) : thousands.toFixed(1)}k`;
}

function pluralProviders(count: number): string {
  return `${count} ${count === 1 ? 'provider' : 'providers'}`;
}

/** FR-020: while providers are still answering the heading says how many have. */
function groupProgressCopy(answered: number): string {
  return `${pluralProviders(answered)} answered`;
}

/** FR-021: the footer provider line, e.g. `4 providers answered · BSPlayer not answering`. */
function providerLineCopy(answered: number, notAnswering: readonly string[]): string {
  return [
    `${pluralProviders(answered)} answered`,
    ...notAnswering.map((id) => `${id} not answering`),
  ].join(' · ');
}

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

const SEARCH_PROBLEM_COPY: Record<string, string> = {
  search_rate_limited: SUBTITLE_SEARCH_RATE_LIMITED_COPY,
  provider_timeout: SUBTITLE_PROVIDER_TIMEOUT_COPY,
  invalid_request: SUBTITLE_INVALID_REQUEST_COPY,
  provider_unavailable: SUBTITLE_PROVIDER_FAILURE_COPY,
  provider_not_configured: SUBTITLE_PROVIDER_FAILURE_COPY,
  read_only_library: SUBTITLE_PROVIDER_FAILURE_COPY,
};

function searchProblemCopy(problem: SubtitleProblem): string {
  return (problem.reason && SEARCH_PROBLEM_COPY[problem.reason]) || SUBTITLE_SEARCH_FAILURE_COPY;
}

function readOnlyCopy(availability: { reason: string } | null): string {
  const reason = availability?.reason.trim();
  return reason && reason !== 'read_only_library'
    ? `${SUBTITLE_READ_ONLY_COPY} (${reason})`
    : SUBTITLE_READ_ONLY_COPY;
}

function QuotaLine({ quota }: { quota: SubtitleQuota | null }) {
  const remaining = numericValue(quota?.remainingDownloads ?? null);
  if (remaining === null) {
    return <span className="subtitles-tab-quota">{SUBTITLE_QUOTA_UNAVAILABLE_COPY}</span>;
  }
  const localReset = formatResetTime(quota?.resetAtUtc ?? null);
  const count = formatCount(remaining);
  return (
    <span className="subtitles-tab-quota">
      {localReset
        ? `Quota: ${count} downloads left, resets ${localReset}`
        : `Quota: ${count} downloads left`}
    </span>
  );
}

/** FR-021: name, state, failure reason and downloads left with the reset where known. */
function providerStateCopy(summary: SubtitleProviderSummary): string {
  const remaining = numericValue(summary.quota?.remainingDownloads ?? null);
  const failing = summary.outcomes.find((outcome) => outcome.state !== 'ok');
  if (!failing) return remaining === 0 ? 'out of quota' : 'answered';
  if (failing.reason === 'off') return 'off';
  return `failed: ${failing.reason}`;
}

function ProviderDetails({
  summaries,
  languages,
}: {
  summaries: readonly SubtitleProviderSummary[];
  languages: SubtitleAcquisition['languages'];
}) {
  if (summaries.length === 0) return null;
  return (
    <ul className="subtitles-tab-providers" aria-label={SUBTITLE_PROVIDER_SUMMARY_LABEL}>
      {summaries.map((summary) => (
        <li key={summary.providerId} className="subtitles-tab-provider-summary">
          <span className="subtitles-tab-provider-name">{summary.providerId}</span>
          <span className="find-provider-state">{providerStateCopy(summary)}</span>
          {summary.outcomes.map((outcome) => (
            <span key={outcome.language} className="subtitles-tab-provider-outcome">
              {subtitleProviderOutcomeCopy(
                languages.find((language) => language.code === outcome.language)?.englishName ??
                  outcome.language,
                outcome.state,
                outcome.reason,
              )}
            </span>
          ))}
          <QuotaLine quota={summary.quota} />
        </li>
      ))}
    </ul>
  );
}

function sameTrack(candidate: SubtitleCandidate, tracks: readonly SubtitleTrack[]): boolean {
  return tracks.some(
    (track) =>
      track.releaseName === candidate.releaseName &&
      track.provider === candidate.providerId &&
      track.language === candidate.language,
  );
}

/** FR-025: a row this batch downloaded now lives on the movie, so it is untickable. */
function resolveRowReason(
  candidate: SubtitleCandidate,
  tracks: readonly SubtitleTrack[],
  quotaByProvider: ReadonlyMap<string, SubtitleQuota | null>,
  readOnly: boolean,
  batchRow: SubtitleBatchRow | undefined,
): string | null {
  if (readOnly) return null;
  if (batchRow?.status === 'done') return ON_THIS_MOVIE_COPY;
  return rowReason(candidate, tracks, quotaByProvider.get(candidate.providerId) ?? null);
}

/** FR-022: the metered spend of the current selection, counted per provider. */
function countSelectedSpend(
  candidates: readonly SubtitleCandidate[],
  selectedCandidateIds: readonly string[],
): Map<string, number> {
  const spend = new Map<string, number>();
  for (const candidate of candidates) {
    if (!selectedCandidateIds.includes(candidate.candidateId)) continue;
    spend.set(candidate.providerId, (spend.get(candidate.providerId) ?? 0) + 1);
  }
  return spend;
}

/** FR-019: the reason a row cannot be ticked, or null when it can be. */
function rowReason(
  candidate: SubtitleCandidate,
  tracks: readonly SubtitleTrack[],
  quota: SubtitleQuota | null,
): string | null {
  if (sameTrack(candidate, tracks)) return ON_THIS_MOVIE_COPY;
  if (numericValue(quota?.remainingDownloads ?? null) === 0) {
    const localReset = formatResetTime(quota?.resetAtUtc ?? null);
    return localReset ? outOfQuotaResetCopy(localReset) : OUT_OF_QUOTA_COPY;
  }
  return null;
}

interface ResultRowProps {
  candidate: SubtitleCandidate;
  checked: boolean;
  disabled: boolean;
  reason: string | null;
  /** FR-023: this row's place in the running or last batch, when it has one. */
  batchRow?: SubtitleBatchRow;
  onToggle: (candidateId: string) => void;
}

/**
 * FR-018: clicking anywhere on the row, the native checkbox, or the checkbox label, and
 * pressing Space on the focused checkbox, each toggle the tick exactly once. There is no
 * per-row Get button.
 */
function ResultRow({ candidate, checked, disabled, reason, batchRow, onToggle }: ResultRowProps) {
  const checkboxId = useId();
  return (
    <tr
      className="subtitles-tab-candidate"
      data-row-reason={reason ?? undefined}
      onClick={disabled ? undefined : () => onToggle(candidate.candidateId)}
    >
      <td className="find-col-tick">
        <input
          id={checkboxId}
          type="checkbox"
          className="subtitles-tab-candidate-select"
          aria-label={subtitleSelectCandidateLabel(candidate.releaseName)}
          checked={checked}
          disabled={disabled}
          onClick={(event) => event.stopPropagation()}
          onKeyDown={(event) => {
            // FR-018/FR-030: Space toggles the tick exactly once and never reaches the player.
            if (event.key !== ' ' && event.key !== 'Spacebar') return;
            event.preventDefault();
            event.stopPropagation();
            if (!disabled) onToggle(candidate.candidateId);
          }}
          onChange={() => onToggle(candidate.candidateId)}
        />
      </td>
      <td className="find-col-release">
        <label
          htmlFor={checkboxId}
          className="subtitles-tab-release"
          onClick={(event) => event.stopPropagation()}
        >
          {candidate.releaseName}
        </label>
        {reason ? <span className="find-row-reason">{reason}</span> : null}
        {batchRow ? (
          <span className="find-row-batch" role="status">
            {batchRowCopy(batchRow)}
          </span>
        ) : null}
      </td>
      <td className="find-col-match">
        <span className="subtitles-tab-metric">{formatMatchPercent(candidate.matchPercent)}</span>
        {candidate.hashMatch ? <span className="find-exact-file">{EXACT_FILE_COPY}</span> : null}
      </td>
      <td className="find-col-downloads">
        <span className="subtitles-tab-metric">{formatCompactCount(candidate.downloadCount)}</span>
      </td>
      <td className="find-col-provider">
        <span className="subtitles-tab-provider">{candidate.providerId}</span>
      </td>
    </tr>
  );
}

interface SearchGroupProps {
  group: SubtitleSearchGroup;
  acquisition: SubtitleAcquisition;
  tracks: readonly SubtitleTrack[];
  readOnly: boolean;
  batchRows: ReadonlyMap<string, SubtitleBatchRow>;
  batchActive: boolean;
}

function SearchGroup({
  group,
  acquisition,
  tracks,
  readOnly,
  batchRows,
  batchActive,
}: SearchGroupProps) {
  const option = acquisition.languages.find((language) => language.code === group.language);
  const count = group.candidates.length;
  const heading = option ? subtitleGroupHeading(option, count) : `${group.language} (${count})`;
  const searching = group.status === 'searching';
  const quotaByProvider = new Map(
    acquisition.providerSummaries.map((summary) => [summary.providerId, summary.quota]),
  );

  return (
    <section
      className="subtitles-tab-group"
      data-language={group.language}
      data-group-status={group.status}
    >
      <h3 className="subtitles-tab-heading find-subtitles-group-heading">
        <span className="find-group-name">{heading}</span>
        {searching ? (
          <>
            <span aria-hidden="true"> · </span>
            <span className="find-group-progress">{groupProgressCopy(group.providers.length)}</span>
          </>
        ) : null}
        {group.status !== 'ready' ? (
          <button
            type="button"
            className="lamu-action-quiet"
            aria-label={subtitleRetryLanguageLabel(group.language)}
            onClick={() => acquisition.retrySearch(group.language)}
          >
            {SUBTITLE_RETRY_COPY}
          </button>
        ) : null}
      </h3>
      {group.status === 'incomplete' ? (
        <p className="subtitles-tab-status">{SUBTITLE_SEARCH_INCOMPLETE_COPY}</p>
      ) : null}
      {group.problem ? (
        <p className="subtitles-tab-status">{searchProblemCopy(group.problem)}</p>
      ) : null}
      {group.status === 'ready' && count === 0 ? (
        <p className="subtitles-tab-status">{SUBTITLE_NO_RESULTS_COPY}</p>
      ) : null}
      {count > 0 ? (
        <table className="find-subtitles-table">
          <thead>
            <tr>
              {FIND_SUBTITLES_COLUMNS.map((column) => (
                <th
                  key={column.key}
                  scope="col"
                  className={`find-col-${column.key}`}
                  aria-label={column.label}
                >
                  {column.label}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {group.candidates.map((candidate) => {
              const batchRow = batchRows.get(candidate.candidateId);
              const reason = resolveRowReason(
                candidate,
                tracks,
                quotaByProvider,
                readOnly,
                batchRow,
              );
              return (
                <ResultRow
                  key={candidate.candidateId}
                  candidate={candidate}
                  checked={acquisition.selectedCandidateIds.includes(candidate.candidateId)}
                  disabled={readOnly || batchActive || reason !== null}
                  reason={reason}
                  batchRow={batchRow}
                  onToggle={acquisition.toggleCandidate}
                />
              );
            })}
          </tbody>
        </table>
      ) : null}
    </section>
  );
}

const FOCUSABLE_SELECTOR =
  'button, input, select, textarea, a[href], [tabindex]:not([tabindex="-1"])';

export interface FindSubtitlesDialogProps {
  title: string;
  /** Movie release year for the FR-010 title. Supplied by the player movie context. */
  year?: number | string | null;
  /** True when the player is narrower than ~36rem, which makes the dialog fill the player. */
  narrowPlayer?: boolean;
  /** The dialog-scoped search and movie-scoped batch state owned by the player boundary. */
  acquisition: SubtitleAcquisition;
  /** Installed tracks, used for the "On this movie" row reason (FR-019). */
  playback: SubtitlePlayback;
  onDismiss: () => void;
}

/**
 * The in-player Find subtitles modal (FR-009–FR-021).
 *
 * It renders inside the player boundary so it shows in fullscreen, owns focus containment and
 * player-hotkey arbitration while open, and runs one common dismiss path for its close button,
 * Escape and an outside click. Search is dialog-scoped (FR-014) and detaches on dismissal; the
 * dialog renders acquisition state owned by the player boundary and owns none of it.
 */
export default function FindSubtitlesDialog({
  title,
  year,
  narrowPlayer = false,
  acquisition,
  playback,
  onDismiss,
}: FindSubtitlesDialogProps) {
  const titleId = useId();
  const languageId = useId();
  const dialogRef = useRef<HTMLDivElement | null>(null);
  const [detailsOpen, setDetailsOpen] = useState(false);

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
    Array.from(dialogRef.current?.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTOR) ?? []).filter(
      (element) =>
        !(element as HTMLButtonElement).disabled &&
        element.getAttribute('aria-disabled') !== 'true',
    );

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

  const groups = acquisition.searchGroups;
  const readOnlyGroup = groups.find((group) => group.availability?.enabled === false);
  const readOnlyLine = readOnlyGroup ? readOnlyCopy(readOnlyGroup.availability) : null;
  const answeredProviders = acquisition.providerSummaries.filter(
    (summary) =>
      summary.outcomes.length > 0 && summary.outcomes.every((outcome) => outcome.state === 'ok'),
  ).length;
  const notAnswering = acquisition.providerSummaries
    .filter((summary) => summary.outcomes.some((outcome) => outcome.state !== 'ok'))
    .map((summary) => summary.providerId);

  /** FR-023: the running or last batch's per-row state, keyed by candidate. */
  const batch = acquisition.batch;
  const batchActive = batch?.active === true;
  const batchRows = new Map<string, SubtitleBatchRow>();
  for (const row of batch?.rows ?? []) batchRows.set(row.candidateId, row);
  const selectedCount = acquisition.selectedCandidateIds.length;
  const doneCount = (batch?.rows ?? []).filter((row) => row.status === 'done').length;
  const batchTotal = batch?.rows.length ?? 0;
  const selectedSpend = countSelectedSpend(
    acquisition.candidates,
    acquisition.selectedCandidateIds,
  );
  const quotaByProvider = new Map(
    acquisition.providerSummaries.map((summary) => [summary.providerId, summary.quota]),
  );
  const showDownloadBar = selectedCount > 0 || batch !== null;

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

        <div className="find-subtitles-toolbar">
          <label className="find-subtitles-language-label" htmlFor={languageId}>
            {SUBTITLE_LANGUAGE_LABEL}
          </label>
          <select
            id={languageId}
            className="subtitles-tab-select"
            value={acquisition.language ?? ''}
            onChange={(event) => {
              if (event.target.value) acquisition.selectLanguage(event.target.value);
            }}
            disabled={acquisition.catalogStatus !== 'ready'}
          >
            {acquisition.language === null ? (
              <option value="">{SUBTITLE_CHOOSE_LANGUAGE_COPY}</option>
            ) : null}
            {acquisition.languages.map((language) => (
              <option key={language.code} value={language.code}>
                {`${language.englishName} — ${language.nativeName}`}
              </option>
            ))}
          </select>
          <button
            type="button"
            className="lamu-action-quiet"
            aria-label={SUBTITLE_ADD_LANGUAGE_LABEL}
            disabled={acquisition.catalogStatus !== 'ready' || acquisition.language === null}
            onClick={() => acquisition.addLanguage(acquisition.language ?? '')}
          >
            {SUBTITLE_ADD_LANGUAGE_LABEL}
          </button>
        </div>

        <div
          className={
            narrowPlayer
              ? 'find-subtitles-results find-subtitles-results-narrow'
              : 'find-subtitles-results'
          }
          aria-label={FIND_SUBTITLES_RESULTS_LABEL}
        >
          {readOnlyLine ? <p className="subtitles-tab-status">{readOnlyLine}</p> : null}
          {groups.map((group) => (
            <SearchGroup
              key={group.language}
              group={group}
              acquisition={acquisition}
              tracks={playback.tracks}
              readOnly={readOnlyLine !== null}
              batchRows={batchRows}
              batchActive={batchActive}
            />
          ))}
        </div>

        {showDownloadBar ? (
          <div className="find-download-bar" data-find-download-bar="">
            <p
              className="subtitles-tab-status find-download-count"
              role="status"
              aria-live="polite"
              aria-atomic="true"
            >
              {subtitleSelectedCountCopy(selectedCount)}
            </p>
            {Array.from(selectedSpend, ([providerId, count]) => {
              const remaining = numericValue(
                quotaByProvider.get(providerId)?.remainingDownloads ?? null,
              );
              if (remaining === null) return null;
              return (
                <p key={providerId} className="subtitles-tab-status find-download-spend">
                  {subtitleSelectedSpendCopy(providerId, count, remaining)}
                </p>
              );
            })}
            {batch !== null ? (
              <p className="subtitles-tab-status find-download-progress" role="status">
                {`${doneCount} of ${batchTotal} ${BATCH_PROGRESS_UNIT}`}
              </p>
            ) : null}
            {selectedCount > 0 ? (
              <button
                type="button"
                className="lamu-action-primary find-download-submit"
                disabled={readOnlyLine !== null || batchActive}
                onClick={acquisition.downloadSelected}
              >
                {selectedCount === 1
                  ? DOWNLOAD_AND_PLAY_COPY
                  : `${DOWNLOAD_COUNT_PREFIX} ${selectedCount}`}
              </button>
            ) : null}
          </div>
        ) : null}

        <div className="find-subtitles-footer">
          <div className="find-subtitles-provider-line">
            <p className="subtitles-tab-status">
              {providerLineCopy(answeredProviders, notAnswering)}
            </p>
            <button
              type="button"
              className="lamu-action-quiet"
              aria-expanded={detailsOpen}
              onClick={() => setDetailsOpen((current) => !current)}
            >
              {DETAILS_LABEL}
            </button>
          </div>
          {detailsOpen ? (
            <ProviderDetails
              summaries={acquisition.providerSummaries}
              languages={acquisition.languages}
            />
          ) : null}
        </div>
      </div>
    </div>
  );
}
