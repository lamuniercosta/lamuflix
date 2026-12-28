import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useSubtitleTiming, type UseSubtitleTimingOptions } from './useSubtitleTiming';

interface Deferred<T> {
  promise: Promise<T>;
  resolve: (value: T) => void;
}

function deferred<T>(): Deferred<T> {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((res) => {
    resolve = res;
  });
  return { promise, resolve };
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

async function flush(): Promise<void> {
  await act(async () => {
    for (let index = 0; index < 12; index += 1) await Promise.resolve();
  });
}

function options(overrides: Partial<UseSubtitleTimingOptions> = {}): UseSubtitleTimingOptions {
  return { movieId: 1, trackId: 'token-en', ...overrides };
}

function requestUrl(fetchMock: { mock: { calls: unknown[][] } }, index: number): string {
  const arg = fetchMock.mock.calls[index]?.[0];
  return arg instanceof Request ? arg.url : String(arg);
}

describe('useSubtitleTiming', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval'] });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('does nothing while no track is selected', () => {
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    const { result } = renderHook(() => useSubtitleTiming(options({ trackId: null })));

    expect(result.current).toEqual({ status: 'idle', automaticDelayMs: 0 });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('calls the timing route for the selected track and returns the measured delay', async () => {
    const fetchMock = vi.fn(async () => jsonResponse({ status: 'measured', delayMs: -8200 }));
    vi.stubGlobal('fetch', fetchMock);
    const { result } = renderHook(() => useSubtitleTiming(options()));

    expect(result.current.status).toBe('measuring');
    await flush();

    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(requestUrl(fetchMock, 0)).toContain('/api/movies/1/subtitles/token-en/timing');
    expect(result.current).toEqual({ status: 'measured', automaticDelayMs: -8200 });
  });

  it('polls every 3 s while measuring and stops once a value is measured', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse({ status: 'measuring', delayMs: 0 }))
      .mockResolvedValueOnce(jsonResponse({ status: 'measuring', delayMs: 0 }))
      .mockResolvedValueOnce(jsonResponse({ status: 'measured', delayMs: -5000 }));
    vi.stubGlobal('fetch', fetchMock);
    const { result } = renderHook(() => useSubtitleTiming(options()));
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(result.current.status).toBe('measuring');

    await act(async () => {
      vi.advanceTimersByTime(3000);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await act(async () => {
      vi.advanceTimersByTime(2999);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await act(async () => {
      vi.advanceTimersByTime(1);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(3);
    expect(result.current).toEqual({ status: 'measured', automaticDelayMs: -5000 });

    await act(async () => {
      vi.advanceTimersByTime(9000);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(3);
  });

  it('keeps polling after a 5xx and returns the measured delay once it succeeds', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(new Response(null, { status: 500 }))
      .mockResolvedValueOnce(jsonResponse({ status: 'measured', delayMs: -2500 }));
    vi.stubGlobal('fetch', fetchMock);
    const { result } = renderHook(() => useSubtitleTiming(options()));
    await flush();

    expect(result.current).toEqual({ status: 'measuring', automaticDelayMs: 0 });
    await act(async () => {
      vi.advanceTimersByTime(3000);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(result.current).toEqual({ status: 'measured', automaticDelayMs: -2500 });
  });

  it('keeps polling after a network error and returns the measured delay once it succeeds', async () => {
    const fetchMock = vi
      .fn()
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce(jsonResponse({ status: 'measured', delayMs: 1200 }));
    vi.stubGlobal('fetch', fetchMock);
    const { result } = renderHook(() => useSubtitleTiming(options()));
    await flush();

    expect(result.current).toEqual({ status: 'measuring', automaticDelayMs: 0 });
    await act(async () => {
      vi.advanceTimersByTime(3000);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(result.current).toEqual({ status: 'measured', automaticDelayMs: 1200 });
  });

  it('ends as unclear on a 4xx without polling again', async () => {
    const fetchMock = vi.fn(async () => new Response(null, { status: 404 }));
    vi.stubGlobal('fetch', fetchMock);
    const { result } = renderHook(() => useSubtitleTiming(options()));
    await flush();

    expect(result.current).toEqual({ status: 'unclear', automaticDelayMs: 0 });
    await act(async () => {
      vi.advanceTimersByTime(9000);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('ends as unclear on a malformed body without polling again', async () => {
    const fetchMock = vi.fn(async () => jsonResponse({ status: 'measured', delayMs: 'soon' }));
    vi.stubGlobal('fetch', fetchMock);
    const { result } = renderHook(() => useSubtitleTiming(options()));
    await flush();

    expect(result.current).toEqual({ status: 'unclear', automaticDelayMs: 0 });
    await act(async () => {
      vi.advanceTimersByTime(9000);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('treats an unclear answer as unclear', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonResponse({ status: 'unclear', delayMs: 0 })),
    );
    const { result } = renderHook(() => useSubtitleTiming(options()));
    await flush();
    expect(result.current).toEqual({ status: 'unclear', automaticDelayMs: 0 });
  });

  it('never returns the previous track shift on the render after the track changes', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse({ status: 'measured', delayMs: -8200 }))
      .mockResolvedValueOnce(jsonResponse({ status: 'measuring', delayMs: 0 }));
    vi.stubGlobal('fetch', fetchMock);
    const { result, rerender } = renderHook(
      (props: UseSubtitleTimingOptions) => useSubtitleTiming(props),
      { initialProps: options({ trackId: 'token-en' }) },
    );
    await flush();
    expect(result.current).toEqual({ status: 'measured', automaticDelayMs: -8200 });

    rerender(options({ trackId: 'token-pob' }));
    expect(result.current).toEqual({ status: 'measuring', automaticDelayMs: 0 });
    await flush();
    expect(result.current).toEqual({ status: 'measuring', automaticDelayMs: 0 });

    rerender(options({ trackId: null }));
    expect(result.current).toEqual({ status: 'idle', automaticDelayMs: 0 });
  });

  it('gives up after 10 minutes of measuring', async () => {
    const fetchMock = vi.fn(async () => jsonResponse({ status: 'measuring', delayMs: 0 }));
    vi.stubGlobal('fetch', fetchMock);
    const { result } = renderHook(() => useSubtitleTiming(options()));
    await flush();

    await act(async () => {
      vi.advanceTimersByTime(10 * 60 * 1000 - 1);
    });
    await flush();
    expect(result.current.status).toBe('measuring');

    await act(async () => {
      vi.advanceTimersByTime(1);
    });
    await flush();
    expect(result.current).toEqual({ status: 'unclear', automaticDelayMs: 0 });
    const callsAtTimeout = fetchMock.mock.calls.length;

    await act(async () => {
      vi.advanceTimersByTime(30 * 1000);
    });
    await flush();
    expect(fetchMock.mock.calls.length).toBe(callsAtTimeout);
  });

  it('ignores a late answer after the track changes', async () => {
    const slow = deferred<Response>();
    const fetchMock = vi
      .fn()
      .mockReturnValueOnce(slow.promise)
      .mockResolvedValueOnce(jsonResponse({ status: 'measured', delayMs: -1000 }));
    vi.stubGlobal('fetch', fetchMock);
    const { result, rerender } = renderHook(
      (props: UseSubtitleTimingOptions) => useSubtitleTiming(props),
      { initialProps: options({ trackId: 'token-en' }) },
    );

    rerender(options({ trackId: 'token-pob' }));
    await flush();
    expect(result.current).toEqual({ status: 'measured', automaticDelayMs: -1000 });

    await act(async () => {
      slow.resolve(jsonResponse({ status: 'measured', delayMs: -9000 }));
      await slow.promise;
    });
    await flush();
    expect(result.current).toEqual({ status: 'measured', automaticDelayMs: -1000 });
    expect(requestUrl(fetchMock, 1)).toContain('/api/movies/1/subtitles/token-pob/timing');
  });

  it('stops polling on unmount', async () => {
    const fetchMock = vi.fn(async () => jsonResponse({ status: 'measuring', delayMs: 0 }));
    vi.stubGlobal('fetch', fetchMock);
    const { unmount } = renderHook(() => useSubtitleTiming(options()));
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(1);

    unmount();
    await act(async () => {
      vi.advanceTimersByTime(15000);
    });
    await flush();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });
});
