import { useEffect, useId, useRef, type ChangeEvent } from 'react';
import {
  SUBTITLE_ADD_LANGUAGE_LABEL,
  SUBTITLE_BATCH_DONE_COPY,
  SUBTITLE_BATCH_EXPIRED_COPY,
  SUBTITLE_BATCH_FAILED_COPY,
  SUBTITLE_BATCH_WAITING_COPY,
  SUBTITLE_CHOOSE_LANGUAGE_COPY,
  SUBTITLE_GETTING_COPY,
  SUBTITLE_GET_COPY,
  SUBTITLE_HASH_MATCH_LABEL,
  SUBTITLE_INVALID_REQUEST_COPY,
  SUBTITLE_LANGUAGE_LABEL,
  SUBTITLE_LOCAL_TRACKS_LABEL,
  SUBTITLE_NO_RESULTS_COPY,
  SUBTITLE_PROVIDER_FAILURE_COPY,
  SUBTITLE_PROVIDER_SUMMARY_LABEL,
  SUBTITLE_PROVIDER_TIMEOUT_COPY,
  SUBTITLE_QUOTA_REACHED_COPY,
  SUBTITLE_QUOTA_UNAVAILABLE_COPY,
  SUBTITLE_READY_COPY,
  SUBTITLE_READ_ONLY_COPY,
  SUBTITLE_RETRY_COPY,
  SUBTITLE_RETRY_SEARCH_LABEL,
  SUBTITLE_SEARCHING_COPY,
  SUBTITLE_SEARCH_FAILURE_COPY,
  SUBTITLE_SEARCH_INCOMPLETE_COPY,
  SUBTITLE_SEARCH_RATE_LIMITED_COPY,
  SUBTITLE_STALE_CANDIDATE_COPY,
  subtitleDownloadSelectedLabel,
  subtitleGetLabel,
  subtitleGroupHeading,
  subtitleQuotaReachedResetCopy,
  subtitleProviderOutcomeCopy,
  subtitleRetryLanguageLabel,
  subtitleSelectCandidateLabel,
  subtitleSelectedCountCopy,
  subtitleSelectedSpendCopy,
} from './subtitleCopy';
import SubtitleSelector from './SubtitleSelector';
import {
  formatCount,
  formatMatchPercent,
  formatResetTime,
  numericValue,
  type SubtitleCandidate,
  type SubtitleLanguageOption,
  type SubtitleProblem,
  type SubtitleQuota,
} from './subtitleAcquisition';
import {
  useSubtitleAcquisition,
  type SubtitleAcquisition,
  type SubtitleBatchRow,
  type SubtitleProviderSummary,
  type SubtitleSearchGroup,
} from './useSubtitleAcquisition';
import type { SubtitlePlayback } from './useSubtitlePlayback';
import './SubtitlesTab.css';

export interface SubtitlesTabProps {
  title: string;
  movieId: number;
  playback: SubtitlePlayback;
}

function downloadReasonCopy(problem: SubtitleProblem): string {
  switch (problem.reason) {
    case 'stale_candidate':
      return SUBTITLE_STALE_CANDIDATE_COPY;
    case 'download_quota_exhausted': {
      const localReset = formatResetTime(problem.quota?.resetAtUtc);
      return localReset ? subtitleQuotaReachedResetCopy(localReset) : SUBTITLE_QUOTA_REACHED_COPY;
    }
    case 'read_only_library':
      return SUBTITLE_READ_ONLY_COPY;
    case 'provider_timeout':
      return SUBTITLE_PROVIDER_TIMEOUT_COPY;
    case 'provider_unavailable':
      return SUBTITLE_PROVIDER_FAILURE_COPY;
    case 'invalid_request':
      return SUBTITLE_INVALID_REQUEST_COPY;
    case 'search_rate_limited':
      return SUBTITLE_SEARCH_RATE_LIMITED_COPY;
    default:
      return SUBTITLE_PROVIDER_FAILURE_COPY;
  }
}

function searchReasonCopy(problem: SubtitleProblem): string {
  switch (problem.reason) {
    case 'search_rate_limited':
      return SUBTITLE_SEARCH_RATE_LIMITED_COPY;
    case 'provider_timeout':
      return SUBTITLE_PROVIDER_TIMEOUT_COPY;
    case 'invalid_request':
      return SUBTITLE_INVALID_REQUEST_COPY;
    case 'provider_unavailable':
    case 'provider_not_configured':
    case 'read_only_library':
      return SUBTITLE_PROVIDER_FAILURE_COPY;
    default:
      return SUBTITLE_SEARCH_FAILURE_COPY;
  }
}

function readOnlyCopy(availability: { reason: string } | null): string {
  const reason = availability?.reason.trim();
  return reason && reason !== 'read_only_library'
    ? `${SUBTITLE_READ_ONLY_COPY} (${reason})`
    : SUBTITLE_READ_ONLY_COPY;
}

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

function statusCopy(
  acquisition: SubtitleAcquisition,
  group: SubtitleSearchGroup | undefined,
  readOnly: string | null,
): string | null {
  if (acquisition.downloadProblem) return downloadReasonCopy(acquisition.downloadProblem);
  if (acquisition.searchStatus === 'searching') return SUBTITLE_SEARCHING_COPY;
  if (acquisition.searchProblem) return searchReasonCopy(acquisition.searchProblem);
  if (acquisition.searchStatus === 'incomplete') return readOnly ?? SUBTITLE_SEARCH_INCOMPLETE_COPY;
  if (acquisition.searchStatus === 'ready') {
    if ((group?.candidates.length ?? 0) === 0) return SUBTITLE_NO_RESULTS_COPY;
    if (readOnly) return readOnly;
    return SUBTITLE_READY_COPY;
  }
  return null;
}

function QuotaLine({ quota }: { quota: SubtitleQuota | null }) {
  const remaining = numericValue(quota?.remainingDownloads ?? null);
  if (remaining === null)
    return <p className="subtitles-tab-quota">{SUBTITLE_QUOTA_UNAVAILABLE_COPY}</p>;
  const localReset = formatResetTime(quota?.resetAtUtc ?? null);
  const count = formatCount(remaining);
  return (
    <p className="subtitles-tab-quota">
      {localReset
        ? `Quota: ${count} downloads left, resets ${localReset}`
        : `Quota: ${count} downloads left`}
    </p>
  );
}

function ProviderSummaries({
  summaries,
  languages,
}: {
  summaries: readonly SubtitleProviderSummary[];
  languages: readonly SubtitleLanguageOption[];
}) {
  if (summaries.length === 0) return null;
  return (
    <ul className="subtitles-tab-providers" aria-label={SUBTITLE_PROVIDER_SUMMARY_LABEL}>
      {summaries.map((summary) => (
        <li key={summary.providerId} className="subtitles-tab-provider-summary">
          <span className="subtitles-tab-provider-name">{summary.providerId}</span>
          {summary.outcomes.map((outcome) => {
            const option = languages.find((language) => language.code === outcome.language);
            return (
              <span key={outcome.language} className="subtitles-tab-provider-outcome">
                {subtitleProviderOutcomeCopy(
                  option?.englishName ?? outcome.language,
                  outcome.state,
                  outcome.reason,
                )}
              </span>
            );
          })}
          <QuotaLine quota={summary.quota} />
        </li>
      ))}
    </ul>
  );
}

function CandidateList({
  candidates,
  statusId,
  downloadingId,
  disabled,
  selectionDisabled,
  searching,
  selectedIds,
  batchRows,
  onGet,
  onToggle,
}: {
  candidates: readonly SubtitleCandidate[];
  statusId: string;
  downloadingId: string | null;
  disabled: boolean;
  selectionDisabled: boolean;
  searching: boolean;
  selectedIds: readonly string[];
  batchRows: Readonly<Record<string, SubtitleBatchRow>>;
  onGet: (candidateId: string) => void;
  onToggle: (candidateId: string) => void;
}) {
  if (candidates.length === 0) return null;
  return (
    <ul
      className={
        searching
          ? 'subtitles-tab-candidates subtitles-tab-candidates-searching'
          : 'subtitles-tab-candidates'
      }
    >
      {candidates.map((candidate) => (
        <li key={candidate.candidateId} className="subtitles-tab-candidate">
          <input
            type="checkbox"
            className="subtitles-tab-candidate-select"
            aria-label={subtitleSelectCandidateLabel(candidate.releaseName)}
            checked={selectedIds.includes(candidate.candidateId)}
            disabled={selectionDisabled}
            onChange={() => onToggle(candidate.candidateId)}
          />
          <span className="subtitles-tab-release" tabIndex={0} title={candidate.releaseName}>
            {candidate.releaseName}
          </span>
          <span className="subtitles-tab-provider">{candidate.providerId}</span>
          {candidate.hashMatch ? (
            <span className="subtitles-tab-hash" title={SUBTITLE_HASH_MATCH_LABEL}>
              {SUBTITLE_HASH_MATCH_LABEL}
            </span>
          ) : null}
          <span className="subtitles-tab-metric">{formatMatchPercent(candidate.matchPercent)}</span>
          <span className="subtitles-tab-metric">{formatCount(candidate.downloadCount)}</span>
          {batchRows[candidate.candidateId] ? (
            <span className="subtitles-tab-batch-row" role="status">
              {batchRowCopy(batchRows[candidate.candidateId])}
            </span>
          ) : null}
          <button
            type="button"
            className="lamu-action-quiet"
            aria-label={subtitleGetLabel(candidate.releaseName)}
            aria-describedby={statusId}
            disabled={disabled}
            onClick={() => onGet(candidate.candidateId)}
          >
            {downloadingId === candidate.candidateId ? SUBTITLE_GETTING_COPY : SUBTITLE_GET_COPY}
          </button>
        </li>
      ))}
    </ul>
  );
}

function groupHeading(group: SubtitleSearchGroup, languages: readonly SubtitleLanguageOption[]) {
  const option = languages.find((language) => language.code === group.language);
  return option
    ? subtitleGroupHeading(option, group.candidates.length)
    : `${group.language} (${group.candidates.length})`;
}

export default function SubtitlesTab({ title, movieId, playback }: SubtitlesTabProps) {
  const acquisition = useSubtitleAcquisition(movieId);
  const statusId = useId();
  const languageId = useId();
  const selectionCountId = useId();

  const downloaded = acquisition.lastDownload;
  const { refreshAfterDownload, retryList } = playback;
  useEffect(() => {
    if (downloaded) refreshAfterDownload(downloaded.track);
  }, [downloaded, refreshAfterDownload]);

  const batchRefresh = useRef({ refreshAfterDownload, retryList });
  useEffect(() => {
    batchRefresh.current = { refreshAfterDownload, retryList };
  }, [refreshAfterDownload, retryList]);
  useEffect(() => {
    const settled = acquisition.settledBatch;
    if (!settled || settled.movieId !== movieId) return;
    if (settled.track) batchRefresh.current.refreshAfterDownload(settled.track);
    else batchRefresh.current.retryList();
  }, [acquisition.settledBatch, movieId]);

  const batchRows: Record<string, SubtitleBatchRow> = {};
  for (const row of acquisition.batch?.rows ?? []) batchRows[row.candidateId] = row;
  const selectedCount = acquisition.selectedCandidateIds.length;
  const batchReadOnly = acquisition.searchGroups.some(
    (group) => group.availability?.enabled === false,
  );
  const selectedSpend = new Map<string, number>();
  for (const candidate of acquisition.candidates) {
    if (!acquisition.selectedCandidateIds.includes(candidate.candidateId)) continue;
    selectedSpend.set(candidate.providerId, (selectedSpend.get(candidate.providerId) ?? 0) + 1);
  }

  const activeGroup =
    acquisition.searchGroups.find((group) => group.language === acquisition.language) ??
    acquisition.searchGroups[0];
  const activeLanguage = activeGroup?.language ?? null;
  const readOnly =
    acquisition.availability?.enabled === false ? readOnlyCopy(acquisition.availability) : null;
  const downloading = acquisition.downloadingCandidateId !== null;
  const copy = statusCopy(acquisition, activeGroup, readOnly);
  const retryable =
    acquisition.searchStatus === 'error' ||
    acquisition.searchStatus === 'incomplete' ||
    acquisition.downloadProblem !== null;

  const handleLanguageChange = (event: ChangeEvent<HTMLSelectElement>) => {
    if (!event.target.value) return;
    acquisition.selectLanguage(event.target.value);
  };

  return (
    <section className="subtitles-tab" aria-label="Subtitle search">
      <div className="subtitles-tab-search">
        <label className="subtitles-tab-field" htmlFor={languageId}>
          <span className="subtitles-tab-caption">{SUBTITLE_LANGUAGE_LABEL}</span>
        </label>
        <select
          id={languageId}
          className="subtitles-tab-select"
          value={acquisition.language ?? ''}
          onChange={handleLanguageChange}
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
        <ProviderSummaries
          summaries={acquisition.providerSummaries}
          languages={acquisition.languages}
        />
      </div>

      <div className="subtitles-tab-batch">
        <button
          type="button"
          className="lamu-action-quiet"
          aria-label={subtitleDownloadSelectedLabel(selectedCount)}
          aria-describedby={selectionCountId}
          disabled={batchReadOnly || selectedCount === 0 || acquisition.batch?.active === true}
          onClick={acquisition.downloadSelected}
        >
          {subtitleDownloadSelectedLabel(selectedCount)}
        </button>
        <p
          id={selectionCountId}
          className="subtitles-tab-status"
          role="status"
          aria-live="polite"
          aria-atomic="true"
        >
          {subtitleSelectedCountCopy(selectedCount)}
        </p>
        {Array.from(selectedSpend, ([providerId, count]) => (
          <p key={providerId} className="subtitles-tab-status">
            {subtitleSelectedSpendCopy(providerId, count)}
          </p>
        ))}
      </div>

      <div className="subtitles-tab-tracks">
        <p className="subtitles-tab-heading">{SUBTITLE_LOCAL_TRACKS_LABEL}</p>
        <SubtitleSelector
          title={title}
          listStatus={playback.listStatus}
          contentStatus={playback.contentStatus}
          tracks={playback.tracks}
          selectedId={playback.selection?.trackId ?? null}
          onSelect={playback.select}
          onRetryList={playback.retryList}
        />
      </div>

      {acquisition.searchGroups.map((group) => {
        const groupReadOnly =
          group.availability?.enabled === false ? readOnlyCopy(group.availability) : null;
        const showIncomplete =
          group.status === 'incomplete' &&
          (group.language !== activeLanguage || groupReadOnly !== null);
        return (
          <div className="subtitles-tab-group" key={group.language}>
            <h3 className="subtitles-tab-heading">{groupHeading(group, acquisition.languages)}</h3>
            {group.language !== activeLanguage && groupReadOnly ? (
              <p className="subtitles-tab-status">{groupReadOnly}</p>
            ) : null}
            {group.language !== activeLanguage && group.problem ? (
              <p className="subtitles-tab-status">{searchReasonCopy(group.problem)}</p>
            ) : null}
            {showIncomplete ? (
              <p className="subtitles-tab-status">{SUBTITLE_SEARCH_INCOMPLETE_COPY}</p>
            ) : null}
            <CandidateList
              candidates={group.candidates}
              statusId={statusId}
              downloadingId={acquisition.downloadingCandidateId}
              disabled={groupReadOnly !== null || downloading || group.status === 'searching'}
              selectionDisabled={groupReadOnly !== null || acquisition.batch?.active === true}
              searching={group.status === 'searching'}
              selectedIds={acquisition.selectedCandidateIds}
              batchRows={batchRows}
              onGet={acquisition.getCandidate}
              onToggle={acquisition.toggleCandidate}
            />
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
          </div>
        );
      })}

      <p id={statusId} className="subtitles-tab-status" role="status">
        {copy}
      </p>
      {retryable ? (
        <button
          type="button"
          className="lamu-action-quiet"
          aria-label={SUBTITLE_RETRY_SEARCH_LABEL}
          onClick={() => acquisition.retrySearch()}
        >
          {SUBTITLE_RETRY_COPY}
        </button>
      ) : null}
    </section>
  );
}
