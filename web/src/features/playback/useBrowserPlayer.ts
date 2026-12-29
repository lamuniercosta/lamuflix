import {
  useCallback,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type RefObject,
} from 'react';
import {
  BOOST_MAX_PERCENT,
  BOOST_MIN_PERCENT,
  PLAYBACK_SPEEDS,
  type PlaybackSpeed,
} from './playerCopy';
import { attachHlsPlaylist, type HlsAttachment } from './hlsAdapter';
import { discoverHlsPlaylist, prepareDeadlineReached } from './hlsDiscovery';
import {
  playedStepSeconds,
  reconnectDelayMs,
  reconnectDownBudgetReached,
  reconnectPlayedReached,
} from './reconnectBackoff';

export type PlayerStatus =
  | 'loading'
  | 'playing'
  | 'paused'
  | 'buffering'
  | 'preparing'
  | 'autoplay-blocked'
  | 'ended'
  | 'error';

export interface MediaDiagnostic {
  mediaErrorCode: number | null;
  networkState: number | null;
}

export interface UseBrowserPlayerOptions {
  streamUrl: string;
  movieId?: number | string;
  onDiagnostic?: (diagnostic: MediaDiagnostic) => void;
}

interface PlaybackContinuity {
  time: number;
  canSeek: boolean;
  paused: boolean;
  volume: number;
  muted: boolean;
  rate: number;
  forceSeek?: boolean;
}

interface ContinuitySnapshot {
  continuity: PlaybackContinuity;
  movieId: number | string | undefined;
}

interface ReconnectState {
  active: boolean;
  waitedMs: number;
  step: number;
  timer: number | null;
  downStartedAt: number | null;
  downMs: number;
  reconnected: boolean;
  playedSeconds: number;
  lastTime: number | null;
  movieId: number | string | undefined;
  streamUrl: string;
}

function inactiveReconnect(
  movieId: number | string | undefined,
  streamUrl: string | undefined,
): ReconnectState {
  return {
    active: false,
    waitedMs: 0,
    step: 0,
    timer: null,
    downStartedAt: null,
    downMs: 0,
    reconnected: false,
    playedSeconds: 0,
    lastTime: null,
    movieId,
    streamUrl: streamUrl ?? '',
  };
}

interface AudioGraph {
  context: AudioContext;
  gain: GainNode;
}

interface BoostBinding extends AudioGraph {
  element: HTMLVideoElement;
  source: MediaElementAudioSourceNode;
  generation: number;
}

interface BoostSelection {
  movieId: number | string | undefined;
  percent: number;
  active: boolean;
  pending: boolean;
}

export interface BrowserPlayerControls {
  status: PlayerStatus;
  videoRef: RefObject<HTMLVideoElement | null>;
  elementKey: number;
  boostSupported: boolean;
  boostPercent: number;
  boostOptions: readonly number[];
  boostActive: boolean;
  boostPending: boolean;
  setBoost: (percent: number) => void;
  resetBoost: () => void;
  retry: () => void;
  togglePlay: () => void;
  seekBy: (delta: number) => void;
  toggleMute: () => void;
  setPlaybackRate: (rate: PlaybackSpeed) => void;
}

const BOOST_STORAGE_KEY = 'lamuflix:volume-boost:v1';
export const BOOST_PERCENT_OPTIONS = [100, 125, 150, 175, 200, 250, 300] as const;
const DIRECT_STREAM_PATH = /^\/api\/movies\/(\d+)\/stream\/?$/;
const BOOST_BINDING = Symbol.for('lamuflix.playback.boostBinding');

export function isAutoplayDenial(error: unknown): boolean {
  return (
    typeof error === 'object' &&
    error !== null &&
    (error as { name?: unknown }).name === 'NotAllowedError'
  );
}

export function readDiagnostic(video: HTMLVideoElement | null): MediaDiagnostic {
  const code = video?.error?.code;
  return {
    mediaErrorCode: typeof code === 'number' ? code : null,
    networkState: typeof video?.networkState === 'number' ? video.networkState : null,
  };
}

function clampBoost(value: number): number {
  if (!Number.isFinite(value)) return BOOST_MIN_PERCENT;
  return Math.min(BOOST_MAX_PERCENT, Math.max(BOOST_MIN_PERCENT, Math.round(value)));
}

function minimumSelection(movieId: number | string | undefined): BoostSelection {
  return { movieId, percent: BOOST_MIN_PERCENT, active: false, pending: false };
}

function effectiveBoost(
  selection: BoostSelection,
  movieId: number | string | undefined,
): BoostSelection {
  return selection.movieId === movieId ? selection : minimumSelection(movieId);
}

function hasWebAudio(): boolean {
  return typeof window !== 'undefined' && typeof window.AudioContext === 'function';
}

function matchesDeliveryPath(streamUrl: string, movieId: number | string | undefined): boolean {
  if (typeof streamUrl !== 'string' || streamUrl.length === 0) return false;
  let resolved: URL;
  try {
    resolved = new URL(streamUrl, window.location.href);
  } catch {
    return false;
  }
  if (resolved.protocol !== 'http:' && resolved.protocol !== 'https:') return false;
  if (resolved.origin !== window.location.origin) return false;
  if (resolved.search !== '' || resolved.hash !== '') return false;
  const match = DIRECT_STREAM_PATH.exec(resolved.pathname);
  if (!match) return false;
  if (movieId !== undefined && String(movieId) !== match[1]) return false;
  return true;
}

function readBinding(element: HTMLVideoElement | null): BoostBinding | null {
  if (!element) return null;
  const stored = (element as unknown as Record<symbol, BoostBinding | undefined>)[BOOST_BINDING];
  return stored ?? null;
}

function writeBinding(element: HTMLVideoElement, binding: BoostBinding | null): void {
  Object.defineProperty(element, BOOST_BINDING, {
    configurable: true,
    writable: true,
    enumerable: false,
    value: binding,
  });
}

function applyBoost(graph: AudioGraph, percent: number): void {
  graph.gain.gain.value = percent / 100;
}

async function closeGraph(graph: AudioGraph | null): Promise<void> {
  if (!graph) return;
  try {
    await graph.context.close();
  } catch {
    // A failed close never changes native playback or element ownership.
  }
}

function releaseBinding(binding: BoostBinding | null): void {
  if (!binding) return;
  if (readBinding(binding.element) === binding) writeBinding(binding.element, null);
  try {
    binding.source.disconnect();
  } catch {
    // A refused disconnect never changes native playback or element ownership.
  }
  try {
    binding.gain.disconnect();
  } catch {
    // A refused disconnect never changes native playback or element ownership.
  }
  void closeGraph(binding);
}

function validSeekableRanges(ranges: TimeRanges): Array<{ start: number; end: number }> {
  const valid: Array<{ start: number; end: number }> = [];
  for (let index = 0; index < ranges.length; index += 1) {
    const start = ranges.start(index);
    const end = ranges.end(index);
    if (Number.isFinite(start) && Number.isFinite(end) && end > start) {
      valid.push({ start, end });
    }
  }
  return valid;
}

function clampToSeekable(target: number, ranges: Array<{ start: number; end: number }>): number {
  let nearest = ranges[0].start;
  let bestDistance = Number.POSITIVE_INFINITY;
  for (const range of ranges) {
    if (target >= range.start && target <= range.end) return target;
    const edge = target < range.start ? range.start : range.end;
    const distance = Math.abs(target - edge);
    if (distance < bestDistance) {
      bestDistance = distance;
      nearest = edge;
    }
  }
  return nearest;
}

function captureContinuity(element: HTMLVideoElement): PlaybackContinuity {
  let canSeek = false;
  try {
    const seekable = element.seekable;
    if (seekable && seekable.length > 0) {
      const start = seekable.start(0);
      const end = seekable.end(0);
      canSeek =
        Number.isFinite(start) &&
        Number.isFinite(end) &&
        end > start &&
        element.currentTime >= start;
    }
  } catch {
    canSeek = false;
  }
  return {
    time: element.currentTime,
    canSeek,
    paused: element.paused,
    volume: element.volume,
    muted: element.muted,
    rate: element.playbackRate,
  };
}

export function useBrowserPlayer({
  streamUrl,
  movieId,
  onDiagnostic,
}: UseBrowserPlayerOptions): BrowserPlayerControls {
  const videoRef = useRef<HTMLVideoElement | null>(null);
  const [status, setStatus] = useState<PlayerStatus>('loading');
  const [attempt, setAttempt] = useState(0);
  const [boost, setBoostSelection] = useState<BoostSelection>(() => minimumSelection(movieId));
  const [elementKey, setElementKey] = useState(0);
  const generationRef = useRef(0);
  const elementKeyRef = useRef(0);
  const detachingRef = useRef(false);
  const diagnosticRef = useRef(onDiagnostic);
  const streamUrlRef = useRef(streamUrl);
  const movieIdRef = useRef(movieId);
  const boostSelectionRef = useRef(boost);
  const activationEpochRef = useRef(0);
  const startingRef = useRef<{ epoch: number; generation: number; percent: number } | null>(null);
  const continuityRef = useRef<ContinuitySnapshot | null>(null);
  const pendingContinuityRef = useRef<ContinuitySnapshot | null>(null);
  const pendingSeekRef = useRef<{ time: number; generation: number; force?: boolean } | null>(null);
  const ownedBindingRef = useRef<BoostBinding | null>(null);
  const pendingRecoveryRef = useRef<HTMLVideoElement | null>(null);
  const hadMetadataRef = useRef(false);
  const playbackModeRef = useRef<'direct' | 'hls' | null>(null);
  const statusRef = useRef<PlayerStatus>('loading');
  const reconnectRef = useRef<ReconnectState>(inactiveReconnect(movieId, streamUrl));
  const reconnectSavedRef = useRef<ContinuitySnapshot | null>(null);
  const manualRetryPendingRef = useRef(false);
  const wasPlayingRef = useRef(false);

  useEffect(() => {
    streamUrlRef.current = streamUrl;
  }, [streamUrl]);

  useEffect(() => {
    movieIdRef.current = movieId;
  }, [movieId]);

  const eligible = useMemo(() => matchesDeliveryPath(streamUrl, movieId), [streamUrl, movieId]);
  const boostSupported = eligible && hasWebAudio();
  const activeBoost = effectiveBoost(boost, movieId);

  useEffect(() => {
    if (typeof window === 'undefined') return;
    try {
      window.localStorage.removeItem(BOOST_STORAGE_KEY);
    } catch {
      // A denied storage delete leaves the legacy key in place and playback unaffected.
    }
  }, []);

  useLayoutEffect(() => {
    activationEpochRef.current += 1;
    boostSelectionRef.current = minimumSelection(movieId);
    const binding = readBinding(videoRef.current);
    if (!binding || binding.context.state === 'closed') return;
    ownedBindingRef.current = binding;
    applyBoost(binding, BOOST_MIN_PERCENT);
  }, [movieId]);

  useEffect(() => {
    diagnosticRef.current = onDiagnostic;
  }, [onDiagnostic]);

  useEffect(() => {
    statusRef.current = status;
  }, [status]);

  const cancelReconnectTimer = useCallback(() => {
    const state = reconnectRef.current;
    if (state.timer !== null) window.clearTimeout(state.timer);
    state.timer = null;
  }, []);

  const resetReconnect = useCallback(
    (clearSaved: boolean) => {
      cancelReconnectTimer();
      reconnectRef.current = inactiveReconnect(movieIdRef.current, streamUrlRef.current);
      if (clearSaved) {
        reconnectSavedRef.current = null;
        manualRetryPendingRef.current = false;
      }
    },
    [cancelReconnectTimer],
  );

  const markReconnected = useCallback((video: HTMLVideoElement) => {
    const state = reconnectRef.current;
    if (!state.active || state.reconnected) return;
    state.reconnected = true;
    if (state.downStartedAt !== null) {
      state.downMs += Math.max(0, Date.now() - state.downStartedAt);
      state.downStartedAt = null;
    }
    state.playedSeconds = 0;
    state.lastTime = Number.isFinite(video.currentTime) ? video.currentTime : null;
  }, []);

  const captureForcedContinuity = useCallback(
    (
      video: HTMLVideoElement,
      options: {
        paused?: boolean;
        requireFiniteTime?: boolean;
        storeReconnectSaved?: boolean;
      } = {},
    ): ContinuitySnapshot | null => {
      const captured = captureContinuity(video);
      if (options.requireFiniteTime && !Number.isFinite(captured.time)) return null;
      const continuity: PlaybackContinuity = {
        ...captured,
        ...(options.paused !== undefined ? { paused: options.paused } : {}),
        canSeek: Number.isFinite(captured.time) ? true : captured.canSeek,
        forceSeek: true,
      };
      const snapshot: ContinuitySnapshot = { continuity, movieId: movieIdRef.current };
      continuityRef.current = snapshot;
      if (options.storeReconnectSaved) reconnectSavedRef.current = snapshot;
      return snapshot;
    },
    [],
  );

  const accumulatePlayed = useCallback(
    (video: HTMLVideoElement) => {
      const state = reconnectRef.current;
      if (!state.active) return;
      if (!state.reconnected || video.paused) {
        if (Number.isFinite(video.currentTime)) state.lastTime = video.currentTime;
        return;
      }
      state.playedSeconds += playedStepSeconds(
        state.lastTime,
        video.currentTime,
        video.playbackRate,
      );
      if (Number.isFinite(video.currentTime)) state.lastTime = video.currentTime;
      if (reconnectPlayedReached(state.playedSeconds)) resetReconnect(true);
    },
    [resetReconnect],
  );

  useEffect(() => {
    cancelReconnectTimer();
    reconnectRef.current = inactiveReconnect(movieId, streamUrl);
    reconnectSavedRef.current = null;
    manualRetryPendingRef.current = false;
    wasPlayingRef.current = false;
    hadMetadataRef.current = false;
    playbackModeRef.current = null;
  }, [streamUrl, movieId, cancelReconnectTimer]);

  useEffect(
    () => () => {
      cancelReconnectTimer();
      reconnectRef.current.active = false;
    },
    [cancelReconnectTimer],
  );

  const scheduleReconnect = useCallback(
    (video: HTMLVideoElement | null) => {
      const state = reconnectRef.current;
      if (!state.active) return false;
      if (state.timer !== null) return true;
      if (state.movieId !== movieIdRef.current || state.streamUrl !== streamUrlRef.current) {
        resetReconnect(true);
        return false;
      }
      const delay = reconnectDelayMs(state.step);
      const waitedMs = state.waitedMs + delay;
      state.waitedMs = waitedMs;
      const downMs =
        state.downMs +
        (state.downStartedAt !== null ? Math.max(0, Date.now() - state.downStartedAt) : 0);
      if (reconnectDownBudgetReached(downMs, waitedMs)) {
        reconnectRef.current = inactiveReconnect(state.movieId, state.streamUrl);
        diagnosticRef.current?.(readDiagnostic(video));
        setStatus('error');
        return true;
      }
      state.step += 1;
      setStatus(
        !state.reconnected && reconnectSavedRef.current?.continuity.paused ? 'paused' : 'buffering',
      );
      state.timer = window.setTimeout(() => {
        state.timer = null;
        if (reconnectRef.current !== state || !state.active) return;
        if (state.movieId !== movieIdRef.current || state.streamUrl !== streamUrlRef.current)
          return;
        setAttempt((current) => current + 1);
      }, delay);
      return true;
    },
    [resetReconnect],
  );

  const fail = useCallback(
    (video: HTMLVideoElement | null, generation: number) => {
      if (generation !== generationRef.current) return;
      if (reconnectRef.current.active && scheduleReconnect(video)) return;
      if (reconnectRef.current.active) return;
      diagnosticRef.current?.(readDiagnostic(video));
      setStatus('error');
    },
    [scheduleReconnect],
  );

  const requestPlay = useCallback(
    (video: HTMLVideoElement) => {
      const generation = generationRef.current;
      let started: Promise<void> | undefined;
      try {
        started = video.play();
      } catch {
        fail(video, generation);
        return;
      }
      if (!started || typeof started.catch !== 'function') return;
      started.catch((error: unknown) => {
        if (generation !== generationRef.current) return;
        if (isAutoplayDenial(error)) {
          setStatus('autoplay-blocked');
          return;
        }
        fail(video, generation);
      });
    },
    [fail],
  );

  const recoverElement = useCallback((element: HTMLVideoElement) => {
    if (pendingRecoveryRef.current === element) return;
    continuityRef.current = {
      continuity: captureContinuity(element),
      movieId: movieIdRef.current,
    };
    pendingRecoveryRef.current = element;
    elementKeyRef.current += 1;
    setElementKey(elementKeyRef.current);
  }, []);

  useEffect(() => {
    const video = videoRef.current;
    if (!video) return;
    const isDetaching = () => detachingRef.current;
    wasPlayingRef.current = false;
    const checkProgress = () => {
      accumulatePlayed(video);
    };
    const onPlay = () => {
      wasPlayingRef.current = true;
    };
    const onPlaying = () => {
      wasPlayingRef.current = true;
      const state = reconnectRef.current;
      const wasReconnecting = state.active && !state.reconnected;
      if (wasReconnecting) markReconnected(video);
      else if (state.active && Number.isFinite(video.currentTime)) {
        state.lastTime = video.currentTime;
      }
      if (manualRetryPendingRef.current) {
        manualRetryPendingRef.current = false;
        reconnectSavedRef.current = null;
      }
      if (wasReconnecting && reconnectSavedRef.current?.continuity.paused) {
        video.pause();
        return;
      }
      setStatus('playing');
    };
    const onLoadedMetadata = () => {
      hadMetadataRef.current = true;
      const state = reconnectRef.current;
      const saved = reconnectSavedRef.current;
      if (
        state.active &&
        !state.reconnected &&
        saved?.continuity.paused &&
        Number.isFinite(video.currentTime) &&
        Math.abs(video.currentTime - saved.continuity.time) < 0.01
      ) {
        markReconnected(video);
      }
    };
    const onSeeking = () => {
      const state = reconnectRef.current;
      if (!state.active || state.reconnected) return;
      if (!Number.isFinite(video.currentTime)) return;
      const saved = reconnectSavedRef.current;
      if (!saved || saved.movieId !== movieIdRef.current) return;
      const snapshot: ContinuitySnapshot = {
        continuity: { ...saved.continuity, time: video.currentTime },
        movieId: saved.movieId,
      };
      reconnectSavedRef.current = snapshot;
      continuityRef.current = snapshot;
    };
    const onBuffering = () =>
      setStatus((current) =>
        current === 'playing' || current === 'loading' ? 'buffering' : current,
      );
    const onPause = () => {
      if (!video.error) wasPlayingRef.current = false;
      if (isDetaching()) return;
      if (video.error) return;
      const state = reconnectRef.current;
      if (state.active && !state.reconnected) return;
      setStatus((current) => (current === 'ended' || current === 'error' ? current : 'paused'));
    };
    const onEnded = () => setStatus('ended');
    const onError = () => {
      if (isDetaching()) return;
      const diagnostic = readDiagnostic(video);
      if (reconnectRef.current.active) {
        const state = reconnectRef.current;
        if (state.reconnected) {
          captureForcedContinuity(video, {
            paused: wasPlayingRef.current ? false : undefined,
            storeReconnectSaved: true,
          });
          state.reconnected = false;
          state.playedSeconds = 0;
          state.lastTime = null;
          state.downStartedAt = Date.now();
        }
        scheduleReconnect(video);
        return;
      }
      const hadMetadata = hadMetadataRef.current || video.readyState >= 1;
      if (diagnostic.mediaErrorCode === 2 && hadMetadata && playbackModeRef.current !== 'hls') {
        captureForcedContinuity(video, {
          paused: wasPlayingRef.current ? false : undefined,
          storeReconnectSaved: true,
        });
        const downStartedAt = Date.now();
        reconnectRef.current = {
          active: true,
          waitedMs: 0,
          step: 0,
          timer: null,
          downStartedAt,
          downMs: 0,
          reconnected: false,
          playedSeconds: 0,
          lastTime: null,
          movieId: movieIdRef.current,
          streamUrl: streamUrlRef.current,
        };
        diagnosticRef.current?.(diagnostic);
        scheduleReconnect(video);
        return;
      }
      diagnosticRef.current?.(diagnostic);
      setStatus('error');
    };
    video.addEventListener('play', onPlay);
    video.addEventListener('playing', onPlaying);
    video.addEventListener('loadedmetadata', onLoadedMetadata);
    video.addEventListener('timeupdate', checkProgress);
    video.addEventListener('waiting', onBuffering);
    video.addEventListener('stalled', onBuffering);
    video.addEventListener('pause', onPause);
    video.addEventListener('ended', onEnded);
    video.addEventListener('error', onError);
    video.addEventListener('seeking', onSeeking);
    return () => {
      video.removeEventListener('play', onPlay);
      video.removeEventListener('playing', onPlaying);
      video.removeEventListener('loadedmetadata', onLoadedMetadata);
      video.removeEventListener('timeupdate', checkProgress);
      video.removeEventListener('waiting', onBuffering);
      video.removeEventListener('stalled', onBuffering);
      video.removeEventListener('pause', onPause);
      video.removeEventListener('ended', onEnded);
      video.removeEventListener('error', onError);
      video.removeEventListener('seeking', onSeeking);
    };
  }, [elementKey, accumulatePlayed, captureForcedContinuity, markReconnected, scheduleReconnect]);

  useLayoutEffect(() => {
    const element = videoRef.current;
    const binding = readBinding(element);
    if (!binding || !element) return;
    if (eligible && binding.context.state !== 'closed') {
      ownedBindingRef.current = binding;
      return;
    }
    if (ownedBindingRef.current === binding) ownedBindingRef.current = null;
    releaseBinding(binding);
    boostSelectionRef.current = minimumSelection(movieIdRef.current);
    recoverElement(element);
  }, [eligible, recoverElement, streamUrl, elementKey]);

  useEffect(() => {
    const video = videoRef.current;
    if (!video) return;
    if (pendingRecoveryRef.current === video) return;
    pendingRecoveryRef.current = null;
    generationRef.current += 1;
    const generation = generationRef.current;
    const controller = new AbortController();
    let cancelled = false;
    let hls: HlsAttachment | null = null;
    let retryTimer: number | null = null;
    let preparingSince = 0;
    detachingRef.current = false;
    hadMetadataRef.current = false;
    playbackModeRef.current = null;
    setStatus(
      reconnectRef.current.active
        ? !reconnectRef.current.reconnected && reconnectSavedRef.current?.continuity.paused
          ? 'paused'
          : 'buffering'
        : 'loading',
    );
    if (reconnectRef.current.active && reconnectSavedRef.current) {
      continuityRef.current = reconnectSavedRef.current;
    }
    const snapshot = continuityRef.current;
    continuityRef.current = null;
    if (snapshot) {
      pendingContinuityRef.current = snapshot.movieId === movieId ? snapshot : null;
    } else {
      const retained = pendingContinuityRef.current;
      if (retained && retained.movieId !== movieId) pendingContinuityRef.current = null;
    }
    const pending = pendingContinuityRef.current;
    pendingContinuityRef.current = null;
    const continuity = pending && pending.movieId === movieId ? pending.continuity : undefined;

    const isCurrent = () => !cancelled && generation === generationRef.current;

    const onMetadata = () => {
      if (generation !== generationRef.current) return;
      const pendingSeek = pendingSeekRef.current;
      if (!pendingSeek || pendingSeek.generation !== generation) return;
      pendingSeekRef.current = null;
      try {
        const ranges = video.seekable;
        if (!ranges || ranges.length === 0) {
          if (pendingSeek.force) {
            video.currentTime = pendingSeek.time;
            if (continuity?.paused) markReconnected(video);
          }
          return;
        }
        let inRange = false;
        for (let index = 0; index < ranges.length; index += 1) {
          const start = ranges.start(index);
          const end = ranges.end(index);
          if (!Number.isFinite(start) || !Number.isFinite(end) || end <= start) continue;
          if (pendingSeek.time >= start && pendingSeek.time <= end) {
            inRange = true;
            break;
          }
        }
        if (!inRange) return;
        video.currentTime = pendingSeek.time;
        if (continuity?.paused) markReconnected(video);
      } catch {
        return;
      }
    };

    const startDirectPlayback = () => {
      if (!isCurrent()) return;
      playbackModeRef.current = 'direct';
      video.setAttribute('src', streamUrl);
      video.load();
      if (continuity?.canSeek) {
        pendingSeekRef.current = { time: continuity.time, generation, force: continuity.forceSeek };
      } else {
        pendingSeekRef.current = null;
        video.currentTime = 0;
      }
      if (continuity) {
        video.volume = continuity.volume;
        video.muted = continuity.muted;
        video.playbackRate = continuity.rate;
      }
      video.addEventListener('loadedmetadata', onMetadata);
      if (continuity?.paused) {
        setStatus('paused');
      } else {
        requestPlay(video);
      }
    };

    const startHlsPlayback = async (playlistUrl: string) => {
      if (!isCurrent()) return;
      playbackModeRef.current = 'hls';
      const attached = await attachHlsPlaylist({
        video,
        playlistUrl,
        startPosition: continuity?.canSeek ? continuity.time : 0,
        onRetry: () => {
          if (isCurrent()) setStatus('loading');
        },
        onFatal: () => fail(video, generation),
      });
      if (!isCurrent()) {
        attached.destroy();
        return;
      }
      hls = attached;
      requestPlay(video);
    };

    const discover = async (): Promise<void> => {
      if (!isCurrent()) return;
      try {
        const result = await discoverHlsPlaylist(streamUrl, { signal: controller.signal });
        if (!isCurrent()) return;
        switch (result.kind) {
          case 'hls':
            await startHlsPlayback(result.playlistUrl);
            return;
          case 'direct':
            startDirectPlayback();
            return;
          case 'preparing': {
            if (reconnectRef.current.active) {
              fail(video, generation);
              return;
            }
            setStatus('preparing');
            if (preparingSince === 0) preparingSince = Date.now();
            if (prepareDeadlineReached(preparingSince, Date.now())) {
              fail(video, generation);
              return;
            }
            retryTimer = window.setTimeout(() => void discover(), result.retryAfterMs);
            return;
          }
          case 'error':
            fail(video, generation);
            return;
        }
      } catch {
        if (!isCurrent()) return;
        fail(video, generation);
      }
    };

    void discover();
    return () => {
      cancelled = true;
      controller.abort();
      if (retryTimer !== null) window.clearTimeout(retryTimer);
      hls?.destroy();
      detachingRef.current = true;
      video.removeEventListener('loadedmetadata', onMetadata);
      if (pendingSeekRef.current?.generation === generation) pendingSeekRef.current = null;
      if (generation === generationRef.current) {
        generationRef.current += 1;
      }
      video.pause();
      video.removeAttribute('src');
      video.load();
    };
  }, [streamUrl, attempt, elementKey, requestPlay, movieId, fail, markReconnected]);

  const applySelection = useCallback(
    (requested: number) => {
      const value = clampBoost(requested);
      const eligibleNow =
        hasWebAudio() && matchesDeliveryPath(streamUrlRef.current, movieIdRef.current);
      if (value !== BOOST_MIN_PERCENT && !eligibleNow) return;
      const recordedIn = movieIdRef.current;
      const epoch = activationEpochRef.current;
      const element = videoRef.current;
      const existing = readBinding(element);
      const bound = existing && existing.context.state !== 'closed' ? existing : null;
      const publish = (next: BoostSelection) => {
        boostSelectionRef.current = next;
        setBoostSelection(next);
      };
      const settle = (patch: Partial<BoostSelection>) => {
        setBoostSelection((current) =>
          current.movieId === recordedIn ? { ...current, ...patch } : current,
        );
      };
      const settleIfCurrent = (patch: Partial<BoostSelection>) => {
        const current = boostSelectionRef.current;
        if (current.movieId !== recordedIn || current.percent !== value) return;
        settle(patch);
      };
      const standDown = () => {
        if (epoch === activationEpochRef.current)
          settleIfCurrent({ active: false, pending: false });
      };

      if (value === BOOST_MIN_PERCENT) {
        activationEpochRef.current += 1;
        publish({ movieId: recordedIn, percent: value, active: bound !== null, pending: false });
        if (!bound) return;
        ownedBindingRef.current = bound;
        applyBoost(bound, BOOST_MIN_PERCENT);
        return;
      }

      publish({ movieId: recordedIn, percent: value, active: bound !== null, pending: !bound });

      if (!element) return;

      if (bound) {
        const generation = generationRef.current;
        bound.generation = generation;
        ownedBindingRef.current = bound;
        applyBoost(bound, value);
        if (bound.context.state === 'suspended') {
          const isStale = () =>
            epoch !== activationEpochRef.current ||
            generation !== generationRef.current ||
            videoRef.current !== element ||
            !element.isConnected ||
            readBinding(element) !== bound;
          const recoverSuspended = () => {
            if (isStale()) return;
            if (ownedBindingRef.current === bound) ownedBindingRef.current = null;
            releaseBinding(bound);
            boostSelectionRef.current = minimumSelection(movieIdRef.current);
            settle({ active: false, pending: false });
            recoverElement(element);
          };
          void (async () => {
            try {
              const resumed = bound.context.resume();
              if (resumed && typeof resumed.then === 'function') await resumed;
              if ((bound.context.state as AudioContextState) !== 'running') {
                recoverSuspended();
              }
            } catch {
              recoverSuspended();
            }
          })();
        }
        return;
      }

      const generation = generationRef.current;
      const inFlight = startingRef.current;
      if (
        inFlight &&
        inFlight.epoch === epoch &&
        inFlight.generation === generation &&
        inFlight.percent === value
      )
        return;
      startingRef.current = { epoch, generation, percent: value };

      void (async () => {
        let graph: AudioGraph | null = null;
        let createdSource: MediaElementAudioSourceNode | null = null;
        try {
          const context = new AudioContext();
          const gain = context.createGain();
          graph = { context, gain };
          gain.connect(context.destination);
          const resumed = context.resume();
          if (resumed && typeof resumed.then === 'function') await resumed;
          if (context.state !== 'running') throw new Error('audio context did not resume');

          const current = videoRef.current;
          const stillCurrent =
            epoch === activationEpochRef.current &&
            generation === generationRef.current &&
            current === element &&
            element.isConnected &&
            matchesDeliveryPath(streamUrlRef.current, movieIdRef.current);
          if (!stillCurrent) {
            await closeGraph(graph);
            standDown();
            return;
          }

          try {
            createdSource = context.createMediaElementSource(element);
          } catch {
            await closeGraph(graph);
            standDown();
            recoverElement(element);
            return;
          }
          try {
            createdSource.connect(gain);
          } catch {
            try {
              createdSource.disconnect();
            } catch {
              // Disconnect failure does not affect the native fallback.
            }
            await closeGraph(graph);
            standDown();
            recoverElement(element);
            return;
          }

          const binding: BoostBinding = {
            context,
            gain,
            source: createdSource,
            element,
            generation: generationRef.current,
          };
          writeBinding(element, binding);
          ownedBindingRef.current = binding;
          applyBoost(
            binding,
            effectiveBoost(boostSelectionRef.current, movieIdRef.current).percent,
          );
          settle({ active: true, pending: false });
        } catch {
          if (createdSource) {
            try {
              createdSource.disconnect();
            } catch {
              // Native playback remains untouched after a failed bind.
            }
          }
          await closeGraph(graph);
          settleIfCurrent({ active: false, pending: false });
        } finally {
          const finished = startingRef.current;
          if (
            finished &&
            finished.epoch === epoch &&
            finished.generation === generation &&
            finished.percent === value
          )
            startingRef.current = null;
        }
      })();
    },
    [recoverElement],
  );

  const resetBoost = useCallback(() => {
    applySelection(BOOST_MIN_PERCENT);
  }, [applySelection]);

  useEffect(
    () => () => {
      const owned = ownedBindingRef.current;
      ownedBindingRef.current = null;
      activationEpochRef.current += 1;
      if (!owned) return;
      if (owned.element.isConnected) return;
      releaseBinding(owned);
    },
    [],
  );

  const retry = useCallback(() => {
    resetReconnect(false);
    if (reconnectSavedRef.current) manualRetryPendingRef.current = true;
    if (!continuityRef.current && statusRef.current === 'error') {
      const saved = reconnectSavedRef.current;
      if (saved && saved.movieId === movieIdRef.current) {
        continuityRef.current = {
          continuity: { ...saved.continuity, paused: false },
          movieId: saved.movieId,
        };
      } else {
        const video = videoRef.current;
        const hadMetadata = hadMetadataRef.current || (video?.readyState ?? 0) >= 1;
        if (video && hadMetadata) {
          captureForcedContinuity(video, { paused: false, requireFiniteTime: true });
        }
      }
    } else if (continuityRef.current) {
      continuityRef.current = {
        continuity: { ...continuityRef.current.continuity, paused: false },
        movieId: continuityRef.current.movieId,
      };
    }
    setStatus('loading');
    setAttempt((current) => current + 1);
  }, [captureForcedContinuity, resetReconnect]);

  const togglePlay = useCallback(() => {
    const video = videoRef.current;
    if (!video) return;
    const reconnectState = reconnectRef.current;
    if (reconnectState.active && !reconnectState.reconnected) {
      const saved = reconnectSavedRef.current;
      if (saved && saved.movieId === movieIdRef.current) {
        const paused = !saved.continuity.paused;
        const updated: ContinuitySnapshot = {
          continuity: { ...saved.continuity, paused },
          movieId: saved.movieId,
        };
        reconnectSavedRef.current = updated;
        continuityRef.current = updated;
        setStatus(paused ? 'paused' : 'buffering');
        return;
      }
    }
    if (status === 'error') return;
    if (status === 'ended') {
      retry();
      return;
    }
    if (video.paused) {
      requestPlay(video);
      return;
    }
    video.pause();
  }, [requestPlay, retry, status]);

  const seekBy = useCallback((delta: number) => {
    const video = videoRef.current;
    if (!video) return;
    const reconnectState = reconnectRef.current;
    if (reconnectState.active && !reconnectState.reconnected) {
      const saved = reconnectSavedRef.current;
      if (!saved || saved.movieId !== movieIdRef.current) return;
      if (!Number.isFinite(saved.continuity.time) || !Number.isFinite(delta)) return;
      let target = saved.continuity.time + delta;
      try {
        const ranges = video.seekable;
        if (ranges && ranges.length > 0) {
          const valid = validSeekableRanges(ranges);
          if (valid.length > 0) target = clampToSeekable(target, valid);
        }
      } catch {
        return;
      }
      target = Math.max(0, target);
      const updated: ContinuitySnapshot = {
        continuity: { ...saved.continuity, time: target },
        movieId: saved.movieId,
      };
      reconnectSavedRef.current = updated;
      continuityRef.current = updated;
      return;
    }
    try {
      const ranges = video.seekable;
      if (!ranges || ranges.length === 0) return;
      const valid = validSeekableRanges(ranges);
      if (valid.length === 0) return;
      const current = Number.isFinite(video.currentTime) ? video.currentTime : valid[0].start;
      video.currentTime = clampToSeekable(current + delta, valid);
    } catch {
      return;
    }
  }, []);

  const toggleMute = useCallback(() => {
    const video = videoRef.current;
    if (!video) return;
    video.muted = !video.muted;
  }, []);

  const setPlaybackRate = useCallback((rate: PlaybackSpeed) => {
    const video = videoRef.current;
    if (!video) return;
    if (!PLAYBACK_SPEEDS.includes(rate)) return;
    video.playbackRate = rate;
  }, []);

  return {
    status,
    videoRef,
    elementKey,
    boostSupported,
    boostPercent: activeBoost.percent,
    boostOptions: BOOST_PERCENT_OPTIONS,
    boostActive: activeBoost.active,
    boostPending: activeBoost.pending,
    setBoost: applySelection,
    resetBoost,
    retry,
    togglePlay,
    seekBy,
    toggleMute,
    setPlaybackRate,
  };
}
