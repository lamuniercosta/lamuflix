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

interface ActiveSearch {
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
  language: string,
  added: boolean,
  attempt = 0,
  startedAt = 0,
): SearchSession {
  return {
    language,
    added,
    attempt,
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

function applySettled(session: SearchSession, event: ProviderSettledEvent): SearchSession {
  const knownIds = new Set(session.candidates.map((candidate) => candidate.candidateId));
  const newcomers = event.candidates.filter(
    (candidate) => candidate && !knownIds.has(candidate.candidateId),
  );
  return {
    ...session,
    status: 'searching',
    candidates: [...session.candidates, ...newcomers],
    providers: [...session.providers, event.provider],
    availability: session.availability ?? event.downloadAvailability,
    quota: event.provider.quota ?? session.quota,
  };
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
  const activeSearches = useRef(new Map<string, ActiveSearch>());
  const downloadGeneration = useRef(0);
  const observationSequence = useRef(0);
  const downloadQuotaBarriers = useRef(new Map<string, number>());
  const selectedCandidates = useRef(new Set<string>());
  const activeBatchGeneration = useRef<number | null>(null);
  const batchSequence = useRef(0);
  const settlementSequence = useRef(0);

  /** Aborts and forgets every in-flight dialog search without touching the batch state. */
  const detachSearches = useCallback(() => {
    const searches = activeSearches.current;
    searches.forEach(({ controller }) => controller.abort());
    searches.clear();
  }, []);

  useEffect(() => {
    openGeneration.current += 1;
    const generation = catalogGeneration.current + 1;
    const searches = activeSearches.current;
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
    openGeneration.current += 1;
    const automatic =
      catalog.preferredLanguageCodes.length > 0
        ? catalog.preferredLanguageCodes
        : catalog.defaultLanguage
          ? [catalog.defaultLanguage]
          : [];
    if (automatic.length === 0) return;
    setSessions((current) =>
      current.length > 0
        ? current
        : automatic.map((language) =>
            createSession(language, false, 0, ++observationSequence.current),
          ),
    );
    setChosenLanguage((current) => current ?? automatic[0] ?? null);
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
    const ids = sessions
      .flatMap((session) => rankCandidates(session.candidates))
      .map((candidate) => candidate.candidateId)
      .filter(
        (candidateId, index, all) =>
          selectedCandidates.current.has(candidateId) && all.indexOf(candidateId) === index,
      );
    if (ids.length === 0) return;
    if (
      sessions.some(
        (session) =>
          session.availability?.enabled === false &&
          session.candidates.some((candidate) =>
            selectedCandidates.current.has(candidate.candidateId),
          ),
      )
    ) {
      return;
    }

    const details = new Map<string, SubtitleBatchRow>();
    for (const session of sessions) {
      for (const candidate of session.candidates) {
        if (!selectedCandidates.current.has(candidate.candidateId)) continue;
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
    const rows = ids.map(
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
      const generation = openGeneration.current;
      const key = `${numericId}:${generation}:${session.language}:${session.attempt}`;
      const existing = activeSearches.current.get(session.language);
      if (existing?.key === key) return;
      existing?.controller.abort();
      const controller = new AbortController();
      activeSearches.current.set(session.language, { key, controller });

      /** FR-014: a late answer must belong to the opening and the movie still shown. */
      const isCurrent = () =>
        generation === openGeneration.current &&
        activeSearches.current.get(session.language)?.key === key &&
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

      const url = `/api/movies/${encodeURIComponent(String(numericId))}/subtitles/search?language=${encodeURIComponent(session.language)}`;

      const consumeStream = async (body: ReadableStream<Uint8Array>) => {
        const reader = body.getReader();
        const decoder = new TextDecoder();
        let buffer = '';
        const handleFrame = (frame: string) => {
          const parsed = parseFrame(frame);
          if (!parsed) return;
          if (parsed.event === 'providerSettled') {
            const event = readSettledEvent(parsed.data);
            if (event) {
              update((current) => applySettled(current, event));
              if (mayObserveSearchQuota(event.provider.providerId, session.startedAt)) {
                observeSearchQuota(event.provider.providerId, event.provider.quota);
              }
            }
          } else if (parsed.event === 'searchCompleted') {
            const event = readCompletedEvent(parsed.data);
            if (event) update((current) => ({ ...current, status: 'ready' }));
          }
        };
        try {
          for (;;) {
            const { done, value } = await reader.read();
            if (done) break;
            buffer += decoder.decode(value, { stream: true }).replace(/\r\n/g, '\n');
            let boundary = buffer.indexOf('\n\n');
            while (boundary >= 0) {
              handleFrame(buffer.slice(0, boundary));
              buffer = buffer.slice(boundary + 2);
              boundary = buffer.indexOf('\n\n');
            }
          }
          buffer += decoder.decode();
          if (buffer.trim()) handleFrame(buffer);
        } catch (error) {
          if (isCurrent() && !controller.signal.aborted) {
            reportApiFailure(markApiTransportFailure(error));
            update((current) => ({ ...current, status: 'incomplete' }));
          }
          return;
        }
        update((current) =>
          current.status === 'searching' ? { ...current, status: 'incomplete' } : current,
        );
      };

      void (async () => {
        try {
          const response = await fetch(url, {
            headers: { Accept: 'text/event-stream' },
            signal: controller.signal,
          });
          if (!isCurrent()) return;
          if (!response.ok) {
            const raw = await response.text();
            if (!isCurrent()) return;
            let body: unknown = raw;
            try {
              body = JSON.parse(raw);
            } catch {
              // Non-JSON error bodies keep the generic HTTP failure copy.
            }
            reportApiFailure({ response, error: body });
            update((current) => ({
              ...current,
              status: 'error',
              problem: readSubtitleProblem(body),
            }));
            return;
          }
          const contentType = response.headers.get('content-type') ?? '';
          if (response.body && contentType.includes('text/event-stream')) {
            await consumeStream(response.body);
            return;
          }
          const body = (await response.json()) as SearchResponse;
          if (!isCurrent()) return;
          body.providers?.forEach((provider) => {
            if (mayObserveSearchQuota(provider.providerId, session.startedAt)) {
              observeSearchQuota(provider.providerId, provider.quota);
            }
          });
          const provider = body.providers?.[0] ?? null;
          update((current) => ({
            ...current,
            status: 'ready',
            candidates: body.candidates ?? current.candidates,
            providers: body.providers ?? EMPTY_PROVIDERS,
            availability: body.downloadAvailability ?? current.availability,
            quota: provider?.quota ?? body.quota ?? current.quota,
          }));
        } catch (error) {
          if (!isCurrent()) return;
          reportApiFailure(markApiTransportFailure(error));
          update((current) => ({
            ...current,
            status: 'error',
            problem: UNREACHABLE_PROBLEM,
          }));
        } finally {
          if (activeSearches.current.get(session.language)?.key === key) {
            activeSearches.current.delete(session.language);
          }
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

  const providerSummaries = useMemo<readonly SubtitleProviderSummary[]>(() => {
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
  }, [providerQuotas, sessions]);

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
      return [...current, createSession(languageCode, true, 0, startedAt)];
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
      const session = sessions.find((candidate) =>
        candidate.candidates.some((item) => item.candidateId === candidateId),
      );
      if (!session || (session.status !== 'ready' && session.status !== 'incomplete')) return;
      if (session.availability?.enabled === false) return;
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
