import { describe, expect, it, vi } from 'vitest';
import type { components } from '../../api/types';
import {
  PREPARE_CAP_MS,
  STREAM_PROBLEM_TYPES,
  classifyStreamProblem,
  discoverHlsPlaylist,
  hlsPlaylistUrl,
  prepareDeadlineReached,
} from './hlsDiscovery';

type ProblemDetails = components['schemas']['ProblemDetails'];

const PLAYLIST = '#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-ENDLIST\n';

function problem(type: string, status: number): ProblemDetails {
  return { type, title: 'Any title', status, detail: 'Any detail', traceId: 'trace-1' };
}

function textResponse(body: string, status = 200): Response {
  return new Response(body, {
    status,
    headers: { 'Content-Type': 'application/vnd.apple.mpegurl' },
  });
}

function problemResponse(payload: ProblemDetails, status: number): Response {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'Content-Type': 'application/problem+json', 'Retry-After': '5' },
  });
}

describe('hlsPlaylistUrl', () => {
  it('builds the generated HLS playlist path from a same-origin stream url', () => {
    expect(hlsPlaylistUrl('/api/movies/42/stream')).toBe('/api/movies/42/stream/hls/index.m3u8');
  });

  it('refuses to build an HLS playlist url for another origin', () => {
    expect(hlsPlaylistUrl('https://elsewhere.test/api/movies/42/stream')).toBeNull();
  });
});

describe('discoverHlsPlaylist', () => {
  it('reads a 200 playlist as text with ambient same-origin credentials', async () => {
    const fetchFn = vi.fn().mockResolvedValue(textResponse(PLAYLIST));
    const controller = new AbortController();

    const result = await discoverHlsPlaylist('/api/movies/7/stream', {
      fetchFn,
      signal: controller.signal,
    });

    expect(result).toEqual({
      kind: 'hls',
      playlistUrl: '/api/movies/7/stream/hls/index.m3u8',
    });
    expect(fetchFn).toHaveBeenCalledWith('/api/movies/7/stream/hls/index.m3u8', {
      credentials: 'same-origin',
      signal: controller.signal,
    });
  });

  it('treats a 200 response that is not a playlist as direct play', async () => {
    const fetchFn = vi.fn().mockResolvedValue(textResponse('{"kind":"video"}'));

    await expect(discoverHlsPlaylist('/api/movies/7/stream', { fetchFn })).resolves.toEqual({
      kind: 'direct',
    });
  });

  it('branches on the direct-play problem type and 409 status, not its title', async () => {
    const fetchFn = vi
      .fn()
      .mockResolvedValue(
        problemResponse(
          { ...problem(STREAM_PROBLEM_TYPES.directPlay, 409), title: 'A different title' },
          409,
        ),
      );

    await expect(discoverHlsPlaylist('/api/movies/7/stream', { fetchFn })).resolves.toEqual({
      kind: 'direct',
    });
  });

  it('keeps the HLS-required 409 distinct from the direct-play 409', async () => {
    const fetchFn = vi
      .fn()
      .mockResolvedValue(problemResponse(problem(STREAM_PROBLEM_TYPES.hlsRequired, 409), 409));

    await expect(discoverHlsPlaylist('/api/movies/7/stream', { fetchFn })).resolves.toEqual({
      kind: 'error',
    });
  });

  it('returns the ruled 5 s retry interval for the preparing 503', async () => {
    const fetchFn = vi
      .fn()
      .mockResolvedValue(problemResponse(problem(STREAM_PROBLEM_TYPES.preparing, 503), 503));

    await expect(discoverHlsPlaylist('/api/movies/7/stream', { fetchFn })).resolves.toEqual({
      kind: 'preparing',
      retryAfterMs: 5000,
    });
  });

  it('does not confuse a busy 503 with preparing', async () => {
    const fetchFn = vi
      .fn()
      .mockResolvedValue(problemResponse(problem(STREAM_PROBLEM_TYPES.busy, 503), 503));

    await expect(discoverHlsPlaylist('/api/movies/7/stream', { fetchFn })).resolves.toEqual({
      kind: 'error',
    });
  });

  it('fails for the generation-failed 500 and the shared not-found 404', async () => {
    const failed = vi
      .fn()
      .mockResolvedValue(problemResponse(problem(STREAM_PROBLEM_TYPES.generationFailed, 500), 500));
    const missing = vi
      .fn()
      .mockResolvedValue(problemResponse(problem(STREAM_PROBLEM_TYPES.notFound, 404), 404));

    await expect(discoverHlsPlaylist('/api/movies/7/stream', { fetchFn: failed })).resolves.toEqual(
      { kind: 'error' },
    );
    await expect(
      discoverHlsPlaylist('/api/movies/7/stream', { fetchFn: missing }),
    ).resolves.toEqual({ kind: 'error' });
  });

  it('fails closed when a non-2xx response has no readable problem body', async () => {
    const fetchFn = vi.fn().mockResolvedValue(new Response('not json', { status: 500 }));

    await expect(discoverHlsPlaylist('/api/movies/7/stream', { fetchFn })).resolves.toEqual({
      kind: 'error',
    });
  });
});

describe('prepareDeadlineReached', () => {
  it('ends the Preparing cadence at the ruled 15 min cap', () => {
    expect(prepareDeadlineReached(1000, 1000 + PREPARE_CAP_MS - 1)).toBe(false);
    expect(prepareDeadlineReached(1000, 1000 + PREPARE_CAP_MS)).toBe(true);
  });
});

describe('classifyStreamProblem', () => {
  it('keeps 503 media failures retryable regardless of their problem title', () => {
    expect(classifyStreamProblem(problem(STREAM_PROBLEM_TYPES.busy, 503), 503, 'media')).toBe(
      'retryable',
    );
    expect(classifyStreamProblem(problem(STREAM_PROBLEM_TYPES.preparing, 503), 503, 'media')).toBe(
      'retryable',
    );
  });

  it('makes authorization and generation failures fatal on the media path', () => {
    expect(classifyStreamProblem(null, 403, 'media')).toBe('fatal');
    expect(classifyStreamProblem(null, 401, 'media')).toBe('fatal');
    expect(
      classifyStreamProblem(problem(STREAM_PROBLEM_TYPES.generationFailed, 500), 500, 'media'),
    ).toBe('fatal');
  });
});
