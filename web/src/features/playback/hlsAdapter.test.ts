import { beforeEach, describe, expect, it, vi } from 'vitest';
import { attachHlsPlaylist } from './hlsAdapter';

interface FakeHlsInstance {
  config: Record<string, unknown>;
  attachMedia: ReturnType<typeof vi.fn>;
  loadSource: ReturnType<typeof vi.fn>;
  destroy: ReturnType<typeof vi.fn>;
  emit(event: string, data: unknown): void;
}

const hlsHarness = vi.hoisted(() => {
  const instances: FakeHlsInstance[] = [];

  class FakeHls {
    static readonly Events = {
      MANIFEST_PARSED: 'hlsManifestParsed',
      ERROR: 'hlsError',
    };
    static readonly ErrorTypes = { NETWORK_ERROR: 'networkError' };
    static isSupported = vi.fn(() => true);

    readonly config: Record<string, unknown>;
    readonly listeners = new Map<string, Array<(event: string, data: unknown) => void>>();
    readonly attachMedia = vi.fn();
    readonly loadSource = vi.fn();
    readonly destroy = vi.fn();

    constructor(config: Record<string, unknown>) {
      this.config = config;
      instances.push(this as unknown as FakeHlsInstance);
    }

    on(event: string, listener: (event: string, data: unknown) => void): void {
      const existing = this.listeners.get(event) ?? [];
      existing.push(listener);
      this.listeners.set(event, existing);
    }

    emit(event: string, data: unknown): void {
      for (const listener of this.listeners.get(event) ?? []) listener(event, data);
    }
  }

  return { FakeHls, instances };
});

vi.mock('hls.js', () => ({ default: hlsHarness.FakeHls }));

interface RetryConfig {
  maxNumRetry: number;
  retryDelayMs: number;
  maxRetryDelayMs: number;
  shouldRetry: (
    config: RetryConfig | null | undefined,
    retryCount: number,
    isTimeout: boolean,
    response: { code?: number } | undefined,
    retry: boolean,
  ) => boolean;
}

interface LoadPolicy {
  default: {
    timeoutRetry: RetryConfig;
    errorRetry: RetryConfig;
  };
}

function instance(index = 0): FakeHlsInstance {
  const found = hlsHarness.instances[index];
  if (!found) throw new Error('expected an hls.js instance');
  return found;
}

function errorData(status: number, fatal = true): unknown {
  return {
    type: hlsHarness.FakeHls.ErrorTypes.NETWORK_ERROR,
    details: 'fragLoadError',
    fatal,
    response: { code: status },
  };
}

beforeEach(() => {
  hlsHarness.instances.length = 0;
  vi.mocked(hlsHarness.FakeHls.isSupported).mockReturnValue(true);
});

describe('attachHlsPlaylist', () => {
  it('attaches to the media-chrome video and loads the playlist after configuration', async () => {
    const video = document.createElement('video');
    video.load = vi.fn();

    const handle = await attachHlsPlaylist({
      video,
      playlistUrl: '/api/movies/1/stream/hls/index.m3u8',
      startPosition: 0,
    });

    expect(instance().attachMedia).toHaveBeenCalledWith(video);
    expect(instance().loadSource).toHaveBeenCalledWith('/api/movies/1/stream/hls/index.m3u8');
    expect(instance().config.startPosition).toBe(0);
    expect(instance().config.maxBufferLength).toBe(30);
    expect(instance().config.maxMaxBufferLength).toBe(60);
    expect(instance().config.backBufferLength).toBe(90);
    expect(handle).toHaveProperty('destroy');
  });

  it('sends ambient same-origin credentials only and rejects cross-origin HLS requests', async () => {
    const video = document.createElement('video');
    video.load = vi.fn();
    await attachHlsPlaylist({
      video,
      playlistUrl: '/api/movies/1/stream/hls/index.m3u8',
      startPosition: 0,
    });
    const xhrSetup = instance().config.xhrSetup as (
      xhr: XMLHttpRequest,
      url: string,
    ) => void | Promise<void>;
    const setRequestHeader = vi.fn();
    const xhr = { withCredentials: true, setRequestHeader } as unknown as XMLHttpRequest;

    xhrSetup(xhr, '/api/movies/1/stream/hls/init.mp4');

    expect(xhr.withCredentials).toBe(false);
    expect(setRequestHeader).not.toHaveBeenCalled();
    expect(() => xhrSetup(xhr, 'https://elsewhere.test/api/movies/1/stream/hls/seg-0.m4s')).toThrow(
      /same-origin/i,
    );
  });

  it('retries media 503s and timeouts five seconds apart but never retries 4xx or 500', async () => {
    const video = document.createElement('video');
    video.load = vi.fn();
    await attachHlsPlaylist({
      video,
      playlistUrl: '/api/movies/1/stream/hls/index.m3u8',
      startPosition: 0,
    });
    const policies = instance().config as unknown as {
      fragLoadPolicy: LoadPolicy;
      playlistLoadPolicy: LoadPolicy;
    };
    const retry = policies.fragLoadPolicy.default.errorRetry;

    expect(retry.maxNumRetry).toBe(24);
    expect(retry.retryDelayMs).toBe(5000);
    expect(retry.maxRetryDelayMs).toBe(5000);
    expect(retry.shouldRetry(retry, 0, false, { code: 503 }, true)).toBe(true);
    expect(retry.shouldRetry(retry, 0, true, undefined, true)).toBe(true);
    expect(retry.shouldRetry(retry, 0, false, { code: 403 }, true)).toBe(false);
    expect(retry.shouldRetry(retry, 0, false, { code: 500 }, true)).toBe(false);
    expect(retry.shouldRetry(retry, 24, false, { code: 503 }, true)).toBe(false);
    expect(policies.playlistLoadPolicy.default.errorRetry.maxNumRetry).toBe(24);
  });

  it('restores the resume position once the manifest is parsed', async () => {
    const video = document.createElement('video');
    video.load = vi.fn();
    Object.defineProperty(video, 'currentTime', { configurable: true, writable: true, value: 10 });

    await attachHlsPlaylist({
      video,
      playlistUrl: '/api/movies/1/stream/hls/index.m3u8',
      startPosition: 42,
    });
    instance().emit(hlsHarness.FakeHls.Events.MANIFEST_PARSED, {});

    expect(video.currentTime).toBe(42);
  });

  it('reports retryable and fatal media errors distinctly', async () => {
    const video = document.createElement('video');
    video.load = vi.fn();
    const onRetry = vi.fn();
    const onFatal = vi.fn();
    await attachHlsPlaylist({
      video,
      playlistUrl: '/api/movies/1/stream/hls/index.m3u8',
      startPosition: 0,
      onRetry,
      onFatal,
    });

    instance().emit(hlsHarness.FakeHls.Events.ERROR, errorData(503, false));
    expect(onRetry).toHaveBeenCalledTimes(1);
    expect(onFatal).not.toHaveBeenCalled();

    instance().emit(hlsHarness.FakeHls.Events.ERROR, errorData(200));
    expect(onFatal).toHaveBeenCalledTimes(1);
  });

  it('destroys hls.js and clears the video source on teardown', async () => {
    const video = document.createElement('video');
    const load = vi.fn();
    const removeAttribute = vi.spyOn(video, 'removeAttribute');
    video.load = load;
    const handle = await attachHlsPlaylist({
      video,
      playlistUrl: '/api/movies/1/stream/hls/index.m3u8',
      startPosition: 0,
    });

    handle.destroy();

    expect(instance().destroy).toHaveBeenCalledTimes(1);
    expect(removeAttribute).toHaveBeenCalledWith('src');
    expect(load).toHaveBeenCalledTimes(1);
  });
});
