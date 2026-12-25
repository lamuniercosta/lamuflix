import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { client } from '../../api/client';
import type { components } from '../../api/types';
import { markApiTransportFailure, reportApiFailure } from '../../api/reportApiFailure';
import {
  numericValue,
  readSubtitleProblem,
  type SubtitleCandidate,
  type SubtitleDownloadAvailability,
  type SubtitleLanguageOption,
  type SubtitleProblem,
  type SubtitleQuota,
} from './subtitleAcquisition';

export type SubtitleCatalogStatus = 'loading' | 'ready' | 'error';
export type SubtitleSearchStatus = 'idle' | 'searching' | 'ready' | 'incomplete' | 'error';

type SearchSessionStatus = Exclude<SubtitleSearchStatus, 'idle'>;
type ProviderOutcome = components['schemas']['SubtitleProviderOutcomeDto'];
type ProviderSettledEvent = components['schemas']['SubtitleProviderSettledEventDto'];
type SearchCompletedEvent = components['schemas']['SubtitleSearchStreamCompletedDto'];
type SearchResponse = components['schemas']['SubtitleSearchResponse'];

export interface SubtitleDownloadOutcome {
  track: components['schemas']['SubtitleTrackDto'];
  quota: SubtitleQuota | null;
  language: string;
}

export interface SubtitleSearchGroup {
  language: string;
  added: boolean;
  status: SearchSessionStatus;
  candidates: readonly SubtitleCandidate[];
  providers: readonly ProviderOutcome[];
  quota: SubtitleQuota | null;
  availability: SubtitleDownloadAvailability | null;
  problem: SubtitleProblem | null;
}

interface SearchSession extends SubtitleSearchGroup {
  opening: number;
  attempt: number;
  startedAt: number;
}

export type SubtitleBatchRowStatus = 'waiting' | 'done' | 'failed' | 'expired';

export interface SubtitleBatchRow {
  candidateId: string;
  releaseName: string;
  language: string;
  providerId: string;
  status: SubtitleBatchRowStatus;
  problem: SubtitleProblem | null;
}

export interface SubtitleBatch {
  rows: readonly SubtitleBatchRow[];
  active: boolean;
}

export interface SubtitleBatchSettlement {
  id: number;
  movieId: number;
  track: components['schemas']['SubtitleTrackDto'] | null;
}

export interface SubtitleProviderLanguageOutcome {
  language: string;
  state: string;
  reason: string;
}

export interface SubtitleProviderSummary {
  providerId: string;
  outcomes: readonly SubtitleProviderLanguageOutcome[];
  quota: SubtitleQuota | null;
}

export interface SubtitleAcquisition {
  catalogStatus: SubtitleCatalogStatus;
  languages: readonly SubtitleLanguageOption[];
  language: string | null;
  selectLanguage: (code: string) => void;
  addLanguage: (code: string) => void;
  searchGroups: readonly SubtitleSearchGroup[];
  providerSummaries: readonly SubtitleProviderSummary[];
  searchStatus: SubtitleSearchStatus;
  candidates: readonly SubtitleCandidate[];
  quota: SubtitleQuota | null;
  availability: SubtitleDownloadAvailability | null;
  searchProblem: SubtitleProblem | null;
  downloadProblem: SubtitleProblem | null;
  downloadingCandidateId: string | null;
  lastDownload: SubtitleDownloadOutcome | null;
  selectedCandidateIds: readonly string[];
  batch: SubtitleBatch | null;
  settledBatch: SubtitleBatchSettlement | null;
  getCandidate: (candidateId: string) => void;
  toggleCandidate: (candidateId: string) => void;
  downloadSelected: () => void;
  retrySearch: (language?: string) => void;
  /** DEV-593 FR-014: dismiss detaches the dialog-only search and invalidates the opening. */
  detachSearch: () => void;
  observeDownloadQuota: (providerId: string, quota: SubtitleQuota | null) => void;
}

export interface SubtitleAcquisitionOptions {
  /**
   * DEV-593 FR-014: search runs only while the Find subtitles dialog is open. The catalog read
   * stays at the movie boundary, so a dismissal detaches search without losing a submitted batch.
   */
  active?: boolean;
}

interface CatalogSnapshot {
  defaultLanguage: string | null;
  languages: readonly SubtitleLanguageOption[];
  preferredLanguageCodes: readonly string[];
  status: SubtitleCatalogStatus;
}

interface StartedSearch {
  key: string;
  controller: AbortController;
}

const EMPTY_LANGUAGES: readonly SubtitleLanguageOption[] = [];
const EMPTY_CODES: readonly string[] = [];
const EMPTY_CANDIDATES: readonly SubtitleCandidate[] = [];
const EMPTY_PROVIDERS: readonly ProviderOutcome[] = [];

const INITIAL_CATALOG: CatalogSnapshot = {
  defaultLanguage: null,
  languages: EMPTY_LANGUAGES,
  preferredLanguageCodes: EMPTY_CODES,
  status: 'loading',
};

const UNREACHABLE_PROBLEM: SubtitleProblem = { status: null, reason: null, quota: null };

function createSession(
  opening: number,
  language: string,
  added: boolean,
  startedAt: number,
): SearchSession {
  return {
    opening,
    language,
    added,
    attempt: 0,
    startedAt,
    status: 'searching',
    candidates: EMPTY_CANDIDATES,
    providers: EMPTY_PROVIDERS,
    quota: null,
    availability: null,
    problem: null,
  };
}

function rankCandidates(candidates: readonly SubtitleCandidate[]): readonly SubtitleCandidate[] {
  return [...candidates].sort((left, right) => {
    const byHash = Number(right.hashMatch === true) - Number(left.hashMatch === true);
    if (byHash !== 0) return byHash;
    const byMatch =
      (numericValue(right.matchPercent) ?? -1) - (numericValue(left.matchPercent) ?? -1);
    if (byMatch !== 0) return byMatch;
    const byDownloads =
      (numericValue(right.downloadCount) ?? -1) - (numericValue(left.downloadCount) ?? -1);
    if (byDownloads !== 0) return byDownloads;
    return left.releaseName.localeCompare(right.releaseName);
  });
}

function parseFrame(frame: string): { event: string; data: string } | null {
  let event = 'message';
  const data: string[] = [];
  for (const line of frame.split('\n')) {
    if (line.startsWith('event:')) event = line.slice(6).trim();
    else if (line.startsWith('data:')) data.push(line.slice(5).trimStart());
  }
  return data.length === 0 ? null : { event, data: data.join('\n') };
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function readSettledEvent(data: string): ProviderSettledEvent | null {
  let parsed: unknown;
  try {
    parsed = JSON.parse(data);
  } catch {
    return null;
  }
  if (
    !isRecord(parsed) ||
    !isRecord(parsed['provider']) ||
    !Array.isArray(parsed['candidates']) ||
    !isRecord(parsed['downloadAvailability'])
  ) {
    return null;
  }
  return parsed as unknown as ProviderSettledEvent;
}

function readCompletedEvent(data: string): SearchCompletedEvent | null {
  let parsed: unknown;
  try {
    parsed = JSON.parse(data);
  } catch {
    return null;
  }
  return isRecord(parsed) && typeof parsed['settledProviderCount'] === 'number'
    ? (parsed as unknown as SearchCompletedEvent)
    : null;
}

function collectSelectedCandidateIds(
  sessions: readonly SearchSession[],
  selected: ReadonlySet<string>,
): string[] {
  return sessions
    .flatMap((session) => rankCandidates(session.candidates))
    .map((candidate) => candidate.candidateId)
    .filter(
      (candidateId, index, all) => selected.has(candidateId) && all.indexOf(candidateId) === index,
    );
}

function isDownloadBlocked(
  sessions: readonly SearchSession[],
  selected: ReadonlySet<string>,
): boolean {
  return sessions.some(
    (session) =>
      session.availability?.enabled === false &&
      session.candidates.some((candidate) => selected.has(candidate.candidateId)),
  );
}

function buildBatchRows(
  sessions: readonly SearchSession[],
  ids: readonly string[],
  selected: ReadonlySet<string>,
): SubtitleBatchRow[] {
  const details = new Map<string, SubtitleBatchRow>();
  for (const session of sessions) {
    for (const candidate of session.candidates) {
      if (!selected.has(candidate.candidateId)) continue;
      details.set(candidate.candidateId, {
        candidateId: candidate.candidateId,
        releaseName: candidate.releaseName,
        language: session.language,
        providerId: candidate.providerId,
        status: 'waiting',
        problem: null,
      });
    }
  }
  return ids.map(
    (candidateId) =>
      details.get(candidateId) ?? {
        candidateId,
        releaseName: candidateId,
        language: '',
        providerId: '',
        status: 'waiting' as const,
        problem: null,
      },
  );
}

function summarizeProviders(
  sessions: readonly SearchSession[],
  providerQuotas: Readonly<Record<string, SubtitleQuota | null>>,
): readonly SubtitleProviderSummary[] {
  const byProvider = new Map<string, Map<string, SubtitleProviderLanguageOutcome>>();
  for (const session of sessions) {
    for (const provider of session.providers) {
      let byLanguage = byProvider.get(provider.providerId);
      if (!byLanguage) {
        byLanguage = new Map<string, SubtitleProviderLanguageOutcome>();
        byProvider.set(provider.providerId, byLanguage);
      }
      byLanguage.set(session.language, {
        language: session.language,
        state: provider.state,
        reason: provider.reason,
      });
    }
  }
  return Array.from(byProvider, ([providerId, byLanguage]) => ({
    providerId,
    outcomes: Array.from(byLanguage.values()),
    quota: providerQuotas[providerId] ?? null,
  }));
}

function findReadyCandidateSession(
  sessions: readonly SearchSession[],
  candidateId: string,
): SearchSession | null {
  const session = sessions.find((candidate) =>
    candidate.candidates.some((item) => item.candidateId === candidateId),
  );
  if (!session || (session.status !== 'ready' && session.status !== 'incomplete')) return null;
  return session.availability?.enabled === false ? null : session;
}

/** DEV-552 FR-014: a provider that fails during a retry leaves its earlier rows in place. */
function replacesEarlierRows(event: ProviderSettledEvent): boolean {
  return event.provider.state === 'ok' || event.candidates.length > 0;
}

/**
 * One stream settles each provider once, so any rows it already has come from an earlier search.
 * Every search mints new candidate ids, which is why those rows are replaced by provider.
 */
function applySettled(session: SearchSession, event: ProviderSettledEvent): SearchSession {
  const { providerId } = event.provider;
  const kept = replacesEarlierRows(event)
    ? session.candidates.filter((candidate) => candidate.providerId !== providerId)
    : session.candidates;
  return {
    ...session,
    status: 'searching',
    candidates: [...kept, ...event.candidates],
    providers: [
      ...session.providers.filter((provider) => provider.providerId !== providerId),
      event.provider,
    ],
    availability: session.availability ?? event.downloadAvailability,
    quota: event.provider.quota ?? session.quota,
  };
}

function uniqueIdsByRelease(candidates: readonly SubtitleCandidate[]): Map<string, string | null> {
  const ids = new Map<string, string | null>();
  for (const { candidateId, providerId, releaseName } of candidates) {
    const release = JSON.stringify([providerId, releaseName]);
    ids.set(release, ids.has(release) ? null : candidateId);
  }
  return ids;
}

/**
 * Moves each tick from a replaced row to its renewed one. Different files can share a release
 * name, so a tick moves only when the name is unique on both sides and is dropped otherwise.
 */
function renewTicks(
  ticked: ReadonlySet<string>,
  replaced: readonly SubtitleCandidate[],
  renewed: readonly SubtitleCandidate[],
): Set<string> {
  const renewedIds = uniqueIdsByRelease(renewed);
  const successors = new Map<string, string | null>(
    replaced.map(({ candidateId }) => [candidateId, null]),
  );
  uniqueIdsByRelease(replaced).forEach((candidateId, release) => {
    if (candidateId !== null) successors.set(candidateId, renewedIds.get(release) ?? null);
  });
  renewed.forEach(({ candidateId }) => successors.set(candidateId, candidateId));
  const next = new Set<string>();
  ticked.forEach((candidateId) => {
    const successor = successors.has(candidateId) ? successors.get(candidateId) : candidateId;
    if (successor) next.add(successor);
  });
  return next;
}

type SearchSessionUpdate = (change: (current: SearchSession) => SearchSession) => void;

interface SearchStreamObservers {
  isCurrent: () => boolean;
  aborted: () => boolean;
  update: SearchSessionUpdate;
  renewRows: (
    isReplaced: (candidate: SubtitleCandidate) => boolean,
    renewed: readonly SubtitleCandidate[],
  ) => void;
  mayObserveSearchQuota: (providerId: string, startedAt: number) => boolean;
  observeSearchQuota: (providerId: string, quota: SubtitleQuota | null) => void;
}

function handleProviderSettled(
  data: string,
  startedAt: number,
  observers: SearchStreamObservers,
): void {
  const event = readSettledEvent(data);
  if (!event) return;
  const { providerId } = event.provider;
  observers.update((current) => applySettled(current, event));
  if (replacesEarlierRows(event)) {
    observers.renewRows((candidate) => candidate.providerId === providerId, event.candidates);
  }
  if (observers.mayObserveSearchQuota(providerId, startedAt)) {
    observers.observeSearchQuota(providerId, event.provider.quota);
  }
}

function handleSearchFrame(
  frame: string,
  startedAt: number,
  observers: SearchStreamObservers,
): void {
  const parsed = parseFrame(frame);
  if (!parsed) return;
  if (parsed.event === 'providerSettled') {
    handleProviderSettled(parsed.data, startedAt, observers);
  } else if (parsed.event === 'searchCompleted' && readCompletedEvent(parsed.data)) {
    observers.update((current) => ({ ...current, status: 'ready' }));
  }
}

async function drainSearchStream(
  body: ReadableStream<Uint8Array>,
  onFrame: (frame: string) => void,
): Promise<void> {
  const reader = body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    buffer += decoder.decode(value, { stream: true }).replace(/\r\n/g, '\n');
    let boundary = buffer.indexOf('\n\n');
    while (boundary >= 0) {
      onFrame(buffer.slice(0, boundary));
      buffer = buffer.slice(boundary + 2);
      boundary = buffer.indexOf('\n\n');
    }
  }
  buffer += decoder.decode();
  if (buffer.trim()) onFrame(buffer);
}

async function consumeSearchStream(
  body: ReadableStream<Uint8Array>,
  startedAt: number,
  observers: SearchStreamObservers,
): Promise<void> {
  try {
    await drainSearchStream(body, (frame) => handleSearchFrame(frame, startedAt, observers));
  } catch (error) {
    if (observers.isCurrent() && !observers.aborted()) {
      reportApiFailure(markApiTransportFailure(error));
      observers.update((current) => ({ ...current, status: 'incomplete' }));
    }
    return;
  }
  observers.update((current) =>
    current.status === 'searching' ? { ...current, status: 'incomplete' } : current,
  );
}

async function finishHttpSearchError(
  response: Response,
  observers: SearchStreamObservers,
): Promise<void> {
  const raw = await response.text();
  if (!observers.isCurrent()) return;
  let body: unknown = raw;
  try {
    body = JSON.parse(raw);
  } catch {
    // Non-JSON error bodies keep the generic HTTP failure copy.
  }
  reportApiFailure({ response, error: body });
  observers.update((current) => ({
    ...current,
    status: 'error',
    problem: readSubtitleProblem(body),
  }));
}

function applyJsonSearchBody(
  body: SearchResponse,
  startedAt: number,
  observers: SearchStreamObservers,
): void {
  body.providers?.forEach((provider) => {
    if (observers.mayObserveSearchQuota(provider.providerId, startedAt)) {
      observers.observeSearchQuota(provider.providerId, provider.quota);
    }
  });
  const provider = body.providers?.[0] ?? null;
  observers.update((current) => ({
    ...current,
    status: 'ready',
    candidates: body.candidates ?? current.candidates,
    providers: body.providers ?? EMPTY_PROVIDERS,
    availability: body.downloadAvailability ?? current.availability,
    quota: provider?.quota ?? body.quota ?? current.quota,
  }));
  if (body.candidates) observers.renewRows(() => true, body.candidates);
}

async function dispatchSearchResponse(
  response: Response,
  startedAt: number,
  observers: SearchStreamObservers,
): Promise<void> {
  if (!response.ok) {
    await finishHttpSearchError(response, observers);
    return;
  }
  const contentType = response.headers.get('content-type') ?? '';
  if (response.body && contentType.includes('text/event-stream')) {
    await consumeSearchStream(response.body, startedAt, observers);
    return;
  }
  const body = (await response.json()) as SearchResponse;
  if (!observers.isCurrent()) return;
  applyJsonSearchBody(body, startedAt, observers);
}

export function useSubtitleAcquisition(
  movieId: number | string,
  { active = true }: SubtitleAcquisitionOptions = {},
): SubtitleAcquisition {
  const numericId = Number(movieId);
  const [catalog, setCatalog] = useState<CatalogSnapshot>(INITIAL_CATALOG);
  const [sessions, setSessions] = useState<readonly SearchSession[]>([]);
  const [chosenLanguage, setChosenLanguage] = useState<string | null>(null);
  const [downloadProblem, setDownloadProblem] = useState<SubtitleProblem | null>(null);
  const [downloadingCandidateId, setDownloadingCandidateId] = useState<string | null>(null);
  const [lastDownload, setLastDownload] = useState<SubtitleDownloadOutcome | null>(null);
  const [selectedIds, setSelectedIds] = useState<readonly string[]>([]);
  const [batch, setBatch] = useState<SubtitleBatch | null>(null);
  const [settledBatch, setSettledBatch] = useState<SubtitleBatchSettlement | null>(null);
  const [providerQuotas, setProviderQuotas] = useState<
    Readonly<Record<string, SubtitleQuota | null>>
  >({});

  const catalogGeneration = useRef(0);
  /** DEV-593 FR-014: one identity per dialog opening; dismissal and navigation invalidate it. */
  const openGeneration = useRef(0);
  /** The generation already seeded with automatic sessions; re-runs for it reseed nothing. */
  const seededOpenGeneration = useRef(-1);
  /**
   * The latest search started per language. An entry outlives its stream: React may run the
   * search-start effect for a `searching` snapshot after that stream has already ended, and only
   * the retained key tells that late run apart from an explicit retry.
   */
  const startedSearches = useRef(new Map<string, StartedSearch>());
  const downloadGeneration = useRef(0);
  const observationSequence = useRef(0);
  const downloadQuotaBarriers = useRef(new Map<string, number>());
  const selectedCandidates = useRef(new Set<string>());
  const activeBatchGeneration = useRef<number | null>(null);
  const batchSequence = useRef(0);
  const settlementSequence = useRef(0);

  /** Aborts and forgets every started dialog search without touching the batch state. */
  const detachSearches = useCallback(() => {
    const searches = startedSearches.current;
    searches.forEach(({ controller }) => controller.abort());
    searches.clear();
  }, []);

  useEffect(() => {
    openGeneration.current += 1;
    const generation = catalogGeneration.current + 1;
    const searches = startedSearches.current;
    catalogGeneration.current = generation;
    searches.forEach(({ controller }) => controller.abort());
    searches.clear();
    downloadGeneration.current += 1;
    observationSequence.current = 0;
    downloadQuotaBarriers.current.clear();
    selectedCandidates.current = new Set<string>();
    activeBatchGeneration.current = null;

    void (async () => {
      setCatalog(INITIAL_CATALOG);
      setProviderQuotas({});
      setSessions([]);
      setChosenLanguage(null);
      setDownloadProblem(null);
      setDownloadingCandidateId(null);
      setLastDownload(null);
      setSelectedIds([]);
      setBatch(null);
      setSettledBatch(null);
      let failure: unknown;
      let next: CatalogSnapshot;
      try {
        const result = await client.GET('/api/subtitles/languages');
        if (result.error !== undefined || result.response.status >= 400) failure = result;
        next =
          result.error || !result.data
            ? { ...INITIAL_CATALOG, status: 'error' }
            : {
                defaultLanguage: result.data.defaultLanguage,
                languages: result.data.languages,
                preferredLanguageCodes: result.data.preferredLanguageCodes ?? [],
                status: 'ready',
              };
      } catch (error) {
        if (failure === undefined) failure = error;
        next = { ...INITIAL_CATALOG, status: 'error' };
      }
      if (generation !== catalogGeneration.current) return;
      if (failure !== undefined) reportApiFailure(failure);
      setCatalog(next);
    })();

    return () => {
      if (catalogGeneration.current === generation) catalogGeneration.current += 1;
      searches.forEach(({ controller }) => controller.abort());
      searches.clear();
    };
  }, [numericId]);

  /** Any dismissal stops the dialog-only search work; a submitted batch is untouched (FR-026). */
  useEffect(() => {
    if (active) return;
    detachSearches();
  }, [active, detachSearches]);

  useEffect(() => {
    if (!active || catalog.status !== 'ready') return;
    const automatic =
      catalog.preferredLanguageCodes.length > 0
        ? catalog.preferredLanguageCodes
        : catalog.defaultLanguage
          ? [catalog.defaultLanguage]
          : [];
    if (automatic.length === 0) return;
    // FR-014: one opening seeds one search. Dismissals and movie changes advance the
    // generation, so a re-run for an already-seeded opening (for example a catalog identity
    // change with the dialog open) must neither reseed nor orphan the in-flight search, or a
    // later trigger starts it a second time.
    if (seededOpenGeneration.current === openGeneration.current) return;
    const opening = openGeneration.current;
    seededOpenGeneration.current = opening;
    setChosenLanguage((current) => current ?? automatic[0] ?? null);
    setSessions(
      automatic.map((language) =>
        createSession(opening, language, false, ++observationSequence.current),
      ),
    );
  }, [active, catalog]);

  /**
   * DEV-593 FR-014: an explicit dismissal closes the popup, detaches the dialog-only search and
   * invalidates the opening so a late answer cannot populate a later opening for this movie.
   */
  const detachSearch = useCallback(() => {
    openGeneration.current += 1;
    detachSearches();
    selectedCandidates.current = new Set<string>();
    setSessions([]);
    setSelectedIds([]);
    setChosenLanguage(null);
    setDownloadProblem(null);
    setLastDownload(null);
    setDownloadingCandidateId(null);
  }, [detachSearches]);

  const observeSearchQuota = useCallback((providerId: string, quota: SubtitleQuota | null) => {
    setProviderQuotas((current) =>
      current[providerId] === quota ? current : { ...current, [providerId]: quota },
    );
  }, []);

  const observeDownloadQuota = useCallback((providerId: string, quota: SubtitleQuota | null) => {
    if (!providerId) return;
    downloadQuotaBarriers.current.set(providerId, ++observationSequence.current);
    setProviderQuotas((current) => ({ ...current, [providerId]: quota }));
  }, []);

  const mayObserveSearchQuota = useCallback(
    (providerId: string, startedAt: number) =>
      startedAt > (downloadQuotaBarriers.current.get(providerId) ?? -1),
    [],
  );

  const toggleCandidate = useCallback((candidateId: string) => {
    const next = new Set(selectedCandidates.current);
    if (next.has(candidateId)) next.delete(candidateId);
    else next.add(candidateId);
    selectedCandidates.current = next;
    setSelectedIds([...next]);
  }, []);

  const downloadSelected = useCallback(() => {
    if (activeBatchGeneration.current !== null) return;
    const selected = selectedCandidates.current;
    const ids = collectSelectedCandidateIds(sessions, selected);
    if (ids.length === 0 || isDownloadBlocked(sessions, selected)) return;
    const rows = buildBatchRows(sessions, ids, selected);

    const generation = catalogGeneration.current;
    activeBatchGeneration.current = generation;
    batchSequence.current += 1;
    selectedCandidates.current = new Set<string>();
    setSelectedIds([]);
    setBatch({ rows, active: true });

    void (async () => {
      const progress = [...rows];
      let track: components['schemas']['SubtitleTrackDto'] | null = null;
      for (let index = 0; index < rows.length; index += 1) {
        if (generation !== catalogGeneration.current) return;
        const row = rows[index];
        let rowProblem: SubtitleProblem | null = null;
        let rowQuota: SubtitleQuota | null = null;
        let rowFailure: unknown;
        let downloaded = false;
        try {
          const result = await client.POST('/api/movies/{id}/subtitles/download', {
            params: { path: { id: numericId } },
            body: { candidateId: row.candidateId },
          });
          if (result.error !== undefined || result.response.status >= 400) {
            rowFailure = result;
            rowProblem = readSubtitleProblem(result.error);
          } else {
            downloaded = true;
            rowQuota = result.data.quota ?? null;
            track ??= result.data.track;
          }
        } catch (error) {
          rowProblem = UNREACHABLE_PROBLEM;
          // The API client already marks a transport failure; a plain programming error stays
          // unmarked, so it reports nothing instead of a false network failure.
          rowFailure = error;
        }
        if (generation !== catalogGeneration.current) return;
        if (rowFailure !== undefined) reportApiFailure(rowFailure);
        if (rowProblem?.reason === 'stale_candidate') {
          progress[index] = { ...row, status: 'expired', problem: rowProblem };
        } else if (rowProblem) {
          progress[index] = { ...row, status: 'failed', problem: rowProblem };
        } else {
          progress[index] = { ...row, status: 'done', problem: null };
        }
        if (rowProblem?.quota) observeDownloadQuota(row.providerId, rowProblem.quota);
        else if (downloaded) observeDownloadQuota(row.providerId, rowQuota);
        if (downloaded && row.language) {
          setSessions((current) =>
            current.map((session) =>
              session.language === row.language
                ? { ...session, quota: rowQuota ?? session.quota }
                : session,
            ),
          );
        }
        setBatch({ rows: [...progress], active: true });
      }
      if (generation !== catalogGeneration.current) return;
      activeBatchGeneration.current = null;
      setBatch((current) => (current ? { ...current, active: false } : current));
      settlementSequence.current += 1;
      setSettledBatch({ id: settlementSequence.current, movieId: numericId, track });
    })();
  }, [numericId, observeDownloadQuota, sessions]);

  const startSearch = useCallback(
    (session: SearchSession) => {
      const generation = session.opening;
      if (generation !== openGeneration.current) return;
      const key = `${numericId}:${generation}:${session.language}:${session.attempt}`;
      const existing = startedSearches.current.get(session.language);
      if (existing?.key === key) return;
      existing?.controller.abort();
      const controller = new AbortController();
      startedSearches.current.set(session.language, { key, controller });

      /** FR-014: a late answer must belong to the opening and the movie still shown. */
      const isCurrent = () =>
        generation === openGeneration.current &&
        startedSearches.current.get(session.language)?.key === key &&
        !controller.signal.aborted;
      const update = (change: (current: SearchSession) => SearchSession) => {
        if (!isCurrent()) return;
        setSessions((current) =>
          current.map((candidate) =>
            candidate.language === session.language && candidate.attempt === session.attempt
              ? change(candidate)
              : candidate,
          ),
        );
      };

      const renewRows: SearchStreamObservers['renewRows'] = (isReplaced, renewed) => {
        const replaced = session.candidates.filter(isReplaced);
        if (!isCurrent() || replaced.length === 0) return;
        const next = renewTicks(selectedCandidates.current, replaced, renewed);
        selectedCandidates.current = next;
        setSelectedIds([...next]);
      };

      const url = `/api/movies/${encodeURIComponent(String(numericId))}/subtitles/search?language=${encodeURIComponent(session.language)}`;
      const observers: SearchStreamObservers = {
        isCurrent,
        aborted: () => controller.signal.aborted,
        update,
        renewRows,
        mayObserveSearchQuota,
        observeSearchQuota,
      };

      void (async () => {
        try {
          const response = await fetch(url, {
            headers: { Accept: 'text/event-stream' },
            signal: controller.signal,
          });
          if (!isCurrent()) return;
          await dispatchSearchResponse(response, session.startedAt, observers);
        } catch (error) {
          if (!isCurrent()) return;
          reportApiFailure(markApiTransportFailure(error));
          update((current) => ({
            ...current,
            status: 'error',
            problem: UNREACHABLE_PROBLEM,
          }));
        }
      })();
    },
    [mayObserveSearchQuota, numericId, observeSearchQuota],
  );

  useEffect(() => {
    for (const session of sessions) {
      if (session.status === 'searching') startSearch(session);
    }
  }, [sessions, startSearch]);

  useEffect(
    () => () => {
      downloadGeneration.current += 1;
    },
    [numericId],
  );

  const activeSession =
    sessions.find((session) => session.language === chosenLanguage) ?? sessions[0] ?? null;
  const language = chosenLanguage ?? catalog.defaultLanguage;

  const searchGroups = useMemo<readonly SubtitleSearchGroup[]>(
    () =>
      sessions.map((session) => ({
        language: session.language,
        added: session.added,
        status: session.status,
        candidates: rankCandidates(session.candidates),
        providers: session.providers,
        quota: session.quota,
        availability: session.availability,
        problem: session.problem,
      })),
    [sessions],
  );

  const providerSummaries = useMemo<readonly SubtitleProviderSummary[]>(
    () => summarizeProviders(sessions, providerQuotas),
    [providerQuotas, sessions],
  );

  const candidates = useMemo(
    () => searchGroups.flatMap((group) => group.candidates),
    [searchGroups],
  );

  const searchStatus: SubtitleSearchStatus = !language
    ? 'idle'
    : (activeSession?.status ?? 'searching');

  const selectLanguage = useCallback((code: string) => {
    setDownloadProblem(null);
    setLastDownload(null);
    setChosenLanguage(code);
  }, []);

  const addLanguage = useCallback((code: string) => {
    const languageCode = code.trim();
    if (!languageCode) return;
    setDownloadProblem(null);
    setLastDownload(null);
    setChosenLanguage(languageCode);
    const opening = openGeneration.current;
    const startedAt = ++observationSequence.current;
    setSessions((current) => {
      const existing = current.find((session) => session.language === languageCode);
      if (existing) {
        return current.map((session) =>
          session.language === languageCode
            ? {
                ...session,
                status: 'searching',
                attempt: session.attempt + 1,
                startedAt,
                problem: null,
              }
            : session,
        );
      }
      return [...current, createSession(opening, languageCode, true, startedAt)];
    });
  }, []);

  const retrySearch = useCallback(
    (languageCode?: string) => {
      const target = languageCode ?? chosenLanguage;
      if (!target) return;
      setDownloadProblem(null);
      const startedAt = ++observationSequence.current;
      setSessions((current) =>
        current.map((session) =>
          session.language === target
            ? {
                ...session,
                status: 'searching',
                attempt: session.attempt + 1,
                startedAt,
                problem: null,
              }
            : session,
        ),
      );
    },
    [chosenLanguage],
  );

  const getCandidate = useCallback(
    (candidateId: string) => {
      if (downloadingCandidateId !== null) return;
      const session = findReadyCandidateSession(sessions, candidateId);
      if (!session) return;
      const downloadLanguage = session.language;
      const providerId =
        session.candidates.find((item) => item.candidateId === candidateId)?.providerId ?? '';
      downloadGeneration.current += 1;
      const generation = downloadGeneration.current;
      setDownloadingCandidateId(candidateId);
      setDownloadProblem(null);
      void (async () => {
        let problem: SubtitleProblem | null = null;
        let outcome: SubtitleDownloadOutcome | null = null;
        let failure: unknown;
        try {
          const result = await client.POST('/api/movies/{id}/subtitles/download', {
            params: { path: { id: numericId } },
            body: { candidateId },
          });
          if (result.error !== undefined || result.response.status >= 400) {
            failure = result;
            problem = readSubtitleProblem(result.error);
          } else {
            outcome = {
              track: result.data.track,
              quota: result.data.quota ?? null,
              language: downloadLanguage,
            };
          }
        } catch (error) {
          if (failure === undefined) failure = error;
          problem = UNREACHABLE_PROBLEM;
        }
        if (generation !== downloadGeneration.current) return;
        if (failure !== undefined) reportApiFailure(failure);
        setDownloadingCandidateId(null);
        if (problem) {
          if (problem.quota) observeDownloadQuota(providerId, problem.quota);
          setDownloadProblem(problem);
          return;
        }
        if (outcome) {
          observeDownloadQuota(providerId, outcome.quota);
          setLastDownload(outcome);
          setSessions((current) =>
            current.map((session) =>
              session.language === downloadLanguage
                ? { ...session, quota: outcome?.quota ?? session.quota }
                : session,
            ),
          );
        }
      })();
    },
    [downloadingCandidateId, numericId, observeDownloadQuota, sessions],
  );

  return {
    catalogStatus: catalog.status,
    languages: catalog.status === 'ready' ? catalog.languages : EMPTY_LANGUAGES,
    language,
    selectLanguage,
    addLanguage,
    searchGroups,
    providerSummaries,
    searchStatus,
    candidates,
    quota: activeSession?.quota ?? null,
    availability: activeSession?.availability ?? null,
    searchProblem: activeSession?.problem ?? null,
    downloadProblem,
    downloadingCandidateId,
    lastDownload,
    selectedCandidateIds: selectedIds,
    batch,
    settledBatch,
    getCandidate,
    toggleCandidate,
    downloadSelected,
    retrySearch,
    detachSearch,
    observeDownloadQuota,
  };
}
