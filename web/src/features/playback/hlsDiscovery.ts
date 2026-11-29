import type { components, paths } from '../../api/types';

type ProblemDetails = components['schemas']['ProblemDetails'];

type HlsPlaylistPath = keyof paths & '/api/movies/{id}/stream/hls/index.m3u8';

const HLS_PLAYLIST_PATH: HlsPlaylistPath = '/api/movies/{id}/stream/hls/index.m3u8';

export const STREAM_PROBLEM_TYPES = {
  directPlay: '/problems/stream-direct-play',
  hlsRequired: '/problems/stream-hls-required',
  preparing: '/problems/stream-preparing',
  busy: '/problems/stream-busy',
  generationFailed: '/problems/stream-generation-failed',
  notFound: '/problems/stream-not-found',
} as const;

export const PREPARE_RETRY_MS = 5000;
export const PREPARE_CAP_MS = 15 * 60 * 1000;

export type DiscoveryContext = 'playlist' | 'media';

export type StreamProblemClass = 'direct' | 'preparing' | 'retryable' | 'fatal' | 'unexpected';

export type PlaylistDiscovery =
  | { kind: 'hls'; playlistUrl: string }
  | { kind: 'direct' }
  | { kind: 'preparing'; retryAfterMs: number }
  | { kind: 'error' };

export interface DiscoveryOptions {
  fetchFn?: typeof fetch;
  signal?: AbortSignal;
}

function sameOriginUrl(value: string): URL | null {
  let resolved: URL;
  try {
    resolved = new URL(value, window.location.href);
  } catch {
    return null;
  }
  if (resolved.protocol !== 'http:' && resolved.protocol !== 'https:') return null;
  return resolved.origin === window.location.origin ? resolved : null;
}

export function prepareDeadlineReached(startedAt: number, now: number): boolean {
  return now - startedAt >= PREPARE_CAP_MS;
}

export function hlsPlaylistUrl(streamUrl: string): string | null {
  const resolved = sameOriginUrl(streamUrl);
  if (!resolved) return null;
  const streamPath = resolved.pathname.replace(/\/+$/, '');
  if (!streamPath.endsWith('/stream')) return null;
  return `${streamPath}/hls/index.m3u8`;
}

export function movieHlsPlaylistUrl(movieId: number | string): string {
  return HLS_PLAYLIST_PATH.replace('{id}', String(movieId));
}

export function classifyStreamProblem(
  problem: ProblemDetails | null,
  status: number,
  context: DiscoveryContext,
): StreamProblemClass {
  const type = typeof problem?.type === 'string' ? problem.type : null;
  if (context === 'media') {
    if (status === 503) return 'retryable';
    if (status >= 400) return 'fatal';
    return 'unexpected';
  }
  if (status === 409 && type === STREAM_PROBLEM_TYPES.directPlay) return 'direct';
  if (status === 503 && type === STREAM_PROBLEM_TYPES.preparing) return 'preparing';
  return 'unexpected';
}

async function readProblem(response: Response): Promise<ProblemDetails | null> {
  try {
    const payload: unknown = await response.json();
    if (payload && typeof payload === 'object') return payload as ProblemDetails;
  } catch {
    // A malformed problem body still fails closed through the status code.
  }
  return null;
}

function retryAfterMs(response: Response): number {
  const header = response.headers.get('Retry-After');
  const seconds = header === null ? Number.NaN : Number(header);
  return Number.isFinite(seconds) && seconds > 0 ? seconds * 1000 : PREPARE_RETRY_MS;
}

export async function discoverHlsPlaylist(
  streamUrl: string,
  { fetchFn = fetch, signal }: DiscoveryOptions = {},
): Promise<PlaylistDiscovery> {
  const playlistUrl = hlsPlaylistUrl(streamUrl);
  if (playlistUrl === null) return { kind: 'direct' };

  let response: Response;
  try {
    response = await fetchFn(playlistUrl, { credentials: 'same-origin', signal });
  } catch (error) {
    if (signal?.aborted) return { kind: 'error' };
    throw error;
  }

  if (!response.ok) {
    const problem = await readProblem(response);
    const classification = classifyStreamProblem(problem, response.status, 'playlist');
    if (classification === 'direct') return { kind: 'direct' };
    if (classification === 'preparing') {
      return { kind: 'preparing', retryAfterMs: retryAfterMs(response) };
    }
    return { kind: 'error' };
  }

  const playlistText = await response.text();
  if (!playlistText.trimStart().startsWith('#EXTM3U')) return { kind: 'direct' };
  return { kind: 'hls', playlistUrl };
}
