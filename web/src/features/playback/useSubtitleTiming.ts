import { useEffect, useState } from 'react';
import { client } from '../../api/client';
import type { components } from '../../api/types';

export type SubtitleTimingStatus = 'idle' | 'measuring' | 'measured' | 'unclear';

export interface UseSubtitleTimingOptions {
  movieId: number | string;
  trackId: string | null;
}

export interface SubtitleTimingState {
  status: SubtitleTimingStatus;
  automaticDelayMs: number;
}

type SubtitleTimingDto = components['schemas']['SubtitleTimingDto'];

interface KeyedSubtitleTimingState extends SubtitleTimingState {
  key: string;
}

type TimingFetchOutcome =
  { kind: 'dto'; dto: SubtitleTimingDto } | { kind: 'retry' } | { kind: 'terminal' };

const TIMING_POLL_INTERVAL_MS = 3000;
const TIMING_TIMEOUT_MS = 10 * 60 * 1000;

const IDLE: SubtitleTimingState = { status: 'idle', automaticDelayMs: 0 };
const MEASURING: SubtitleTimingState = { status: 'measuring', automaticDelayMs: 0 };
const UNCLEAR: SubtitleTimingState = { status: 'unclear', automaticDelayMs: 0 };

function timingKey(movieId: number | string, trackId: string): string {
  return JSON.stringify([String(movieId), trackId]);
}

function parseDelayMs(value: number | string): number | null {
  if (typeof value === 'number') return Number.isSafeInteger(value) ? value : null;
  if (!/^-?\d+$/.test(value)) return null;
  const parsed = Number(value);
  return Number.isSafeInteger(parsed) ? parsed : null;
}

function isTimingDto(value: SubtitleTimingDto | undefined): value is SubtitleTimingDto {
  if (value === undefined || value === null || typeof value !== 'object') return false;
  if (value.status !== 'measuring' && value.status !== 'measured' && value.status !== 'unclear') {
    return false;
  }
  return parseDelayMs(value.delayMs) !== null;
}

async function fetchTiming(
  movieId: number | string,
  trackId: string,
  signal: AbortSignal,
): Promise<TimingFetchOutcome> {
  try {
    const result = await client.GET('/api/movies/{id}/subtitles/{trackId}/timing', {
      params: { path: { id: Number(movieId), trackId } },
      signal,
    });
    const status = result.response.status;
    if (status >= 500) return { kind: 'retry' };
    if (status >= 400) return { kind: 'terminal' };
    if (result.error !== undefined || !isTimingDto(result.data)) return { kind: 'terminal' };
    return { kind: 'dto', dto: result.data };
  } catch (error) {
    if (error instanceof SyntaxError) return { kind: 'terminal' };
    if (
      typeof error === 'object' &&
      error !== null &&
      'name' in error &&
      error.name === 'AbortError'
    ) {
      return { kind: 'terminal' };
    }
    return { kind: 'retry' };
  }
}

export function useSubtitleTiming({
  movieId,
  trackId,
}: UseSubtitleTimingOptions): SubtitleTimingState {
  const [snapshot, setSnapshot] = useState<KeyedSubtitleTimingState>({
    key: '',
    ...MEASURING,
  });

  const key = trackId === null ? '' : timingKey(movieId, trackId);

  useEffect(() => {
    if (trackId === null) return;
    const effectKey = timingKey(movieId, trackId);
    let cancelled = false;
    let pollTimer: ReturnType<typeof setTimeout> | null = null;
    const controller = new AbortController();
    const settle = (next: SubtitleTimingState) => {
      if (cancelled) return;
      cancelled = true;
      if (pollTimer !== null) clearTimeout(pollTimer);
      clearTimeout(deadlineTimer);
      controller.abort();
      setSnapshot({ key: effectKey, ...next });
    };
    const deadlineTimer = setTimeout(() => settle(UNCLEAR), TIMING_TIMEOUT_MS);

    const schedulePoll = () => {
      pollTimer = setTimeout(() => {
        void poll();
      }, TIMING_POLL_INTERVAL_MS);
    };

    const poll = async () => {
      if (cancelled) return;
      const outcome = await fetchTiming(movieId, trackId, controller.signal);
      if (cancelled) return;
      if (outcome.kind === 'retry') {
        schedulePoll();
        return;
      }
      if (outcome.kind === 'terminal' || outcome.dto.status === 'unclear') {
        settle(UNCLEAR);
        return;
      }
      if (outcome.dto.status === 'measured') {
        settle({ status: 'measured', automaticDelayMs: parseDelayMs(outcome.dto.delayMs) ?? 0 });
        return;
      }
      schedulePoll();
    };
    void poll();

    return () => {
      cancelled = true;
      if (pollTimer !== null) clearTimeout(pollTimer);
      clearTimeout(deadlineTimer);
      controller.abort();
    };
  }, [movieId, trackId]);

  if (trackId === null) return IDLE;
  if (snapshot.key !== key) return MEASURING;
  return snapshot.status === 'idle'
    ? MEASURING
    : { status: snapshot.status, automaticDelayMs: snapshot.automaticDelayMs };
}
