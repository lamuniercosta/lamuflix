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
}

export interface SubtitleAcquisition {
  catalogStatus: SubtitleCatalogStatus;
  languages: readonly SubtitleLanguageOption[];
  language: string | null;
  selectLanguage: (code: string) => void;
  addLanguage: (code: string) => void;
  searchGroups: readonly SubtitleSearchGroup[];
  searchStatus: SubtitleSearchStatus;
  candidates: readonly SubtitleCandidate[];
  quota: SubtitleQuota | null;
  availability: SubtitleDownloadAvailability | null;
  searchProblem: SubtitleProblem | null;
  downloadProblem: SubtitleProblem | null;
  downloadingCandidateId: string | null;
  lastDownload: SubtitleDownloadOutcome | null;
  getCandidate: (candidateId: string) => void;
  retrySearch: (language?: string) => void;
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

function createSession(language: string, added: boolean, attempt = 0): SearchSession {
  return {
    language,
    added,
    attempt,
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

export function useSubtitleAcquisition(movieId: number | string): SubtitleAcquisition {
  const numericId = Number(movieId);
  const [catalog, setCatalog] = useState<CatalogSnapshot>(INITIAL_CATALOG);
  const [sessions, setSessions] = useState<readonly SearchSession[]>([]);
  const [chosenLanguage, setChosenLanguage] = useState<string | null>(null);
  const [downloadProblem, setDownloadProblem] = useState<SubtitleProblem | null>(null);
  const [downloadingCandidateId, setDownloadingCandidateId] = useState<string | null>(null);
  const [lastDownload, setLastDownload] = useState<SubtitleDownloadOutcome | null>(null);

  const catalogGeneration = useRef(0);
  const activeSearches = useRef(new Map<string, ActiveSearch>());
  const downloadGeneration = useRef(0);

  useEffect(() => {
    const generation = catalogGeneration.current + 1;
    const searches = activeSearches.current;
    catalogGeneration.current = generation;
    searches.forEach(({ controller }) => controller.abort());
    searches.clear();
    downloadGeneration.current += 1;

    void (async () => {
      setCatalog(INITIAL_CATALOG);
      setSessions([]);
      setChosenLanguage(null);
      setDownloadProblem(null);
      setDownloadingCandidateId(null);
      setLastDownload(null);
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
      if (next.status !== 'ready') return;
      const automatic =
        next.preferredLanguageCodes.length > 0
          ? next.preferredLanguageCodes
          : next.defaultLanguage
            ? [next.defaultLanguage]
            : [];
      setSessions(automatic.map((language) => createSession(language, false)));
      setChosenLanguage(automatic[0] ?? null);
    })();

    return () => {
      if (catalogGeneration.current === generation) catalogGeneration.current += 1;
      searches.forEach(({ controller }) => controller.abort());
      searches.clear();
    };
  }, [numericId]);

  const startSearch = useCallback(
    (session: SearchSession) => {
      const key = `${numericId}:${session.language}:${session.attempt}`;
      const existing = activeSearches.current.get(session.language);
      if (existing?.key === key) return;
      existing?.controller.abort();
      const controller = new AbortController();
      activeSearches.current.set(session.language, { key, controller });

      const isCurrent = () =>
        activeSearches.current.get(session.language)?.key === key && !controller.signal.aborted;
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
            if (event) update((current) => applySettled(current, event));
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
    [numericId],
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
    setSessions((current) => {
      const existing = current.find((session) => session.language === languageCode);
      if (existing) {
        return current.map((session) =>
          session.language === languageCode
            ? { ...session, status: 'searching', attempt: session.attempt + 1, problem: null }
            : session,
        );
      }
      return [...current, createSession(languageCode, true)];
    });
  }, []);

  const retrySearch = useCallback(
    (languageCode?: string) => {
      const target = languageCode ?? chosenLanguage;
      if (!target) return;
      setDownloadProblem(null);
      setSessions((current) =>
        current.map((session) =>
          session.language === target
            ? { ...session, status: 'searching', attempt: session.attempt + 1, problem: null }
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
          setDownloadProblem(problem);
          return;
        }
        if (outcome) {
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
    [downloadingCandidateId, numericId, sessions],
  );

  return {
    catalogStatus: catalog.status,
    languages: catalog.status === 'ready' ? catalog.languages : EMPTY_LANGUAGES,
    language,
    selectLanguage,
    addLanguage,
    searchGroups,
    searchStatus,
    candidates,
    quota: activeSession?.quota ?? null,
    availability: activeSession?.availability ?? null,
    searchProblem: activeSession?.problem ?? null,
    downloadProblem,
    downloadingCandidateId,
    lastDownload,
    getCandidate,
    retrySearch,
  };
}
