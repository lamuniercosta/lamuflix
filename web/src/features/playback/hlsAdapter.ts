import type Hls from 'hls.js';
import type { ErrorData, HlsConfig, LoadPolicy, RetryConfig } from 'hls.js';
import { PREPARE_RETRY_MS } from './hlsDiscovery';

const MAX_MEDIA_RETRIES = 24;
const MAX_BUFFER_LENGTH_SECONDS = 30;
const MAX_MAX_BUFFER_LENGTH_SECONDS = 60;
const BACK_BUFFER_LENGTH_SECONDS = 90;

export interface HlsAttachment {
  destroy(): void;
}

export interface AttachHlsOptions {
  video: HTMLVideoElement;
  playlistUrl: string;
  startPosition: number;
  onRetry?: () => void;
  onFatal?: (error: Error) => void;
}

function retryConfig(): RetryConfig {
  return {
    maxNumRetry: MAX_MEDIA_RETRIES,
    retryDelayMs: PREPARE_RETRY_MS,
    maxRetryDelayMs: PREPARE_RETRY_MS,
    shouldRetry: (config, retryCount, isTimeout, response, retry) =>
      retry &&
      retryCount < (config?.maxNumRetry ?? MAX_MEDIA_RETRIES) &&
      (isTimeout || response?.code === 503),
  };
}

function loadPolicy(): LoadPolicy {
  return {
    default: {
      maxTimeToFirstByteMs: 10000,
      maxLoadTimeMs: 20000,
      timeoutRetry: retryConfig(),
      errorRetry: retryConfig(),
    },
  };
}

function configureSameOriginCredentials(config: Partial<HlsConfig>): Partial<HlsConfig> {
  return {
    ...config,
    xhrSetup: (xhr, url) => {
      const requested = new URL(url, window.location.href);
      if (requested.origin !== window.location.origin) {
        throw new Error('HLS requests must stay same-origin.');
      }
      // Same-origin cookies are ambient; no explicit credential header is added.
      xhr.withCredentials = false;
    },
  };
}

function hlsConfig(startPosition: number): Partial<HlsConfig> {
  return configureSameOriginCredentials({
    startPosition,
    maxBufferLength: MAX_BUFFER_LENGTH_SECONDS,
    maxMaxBufferLength: MAX_MAX_BUFFER_LENGTH_SECONDS,
    backBufferLength: BACK_BUFFER_LENGTH_SECONDS,
    fragLoadPolicy: loadPolicy(),
    playlistLoadPolicy: loadPolicy(),
    manifestLoadPolicy: loadPolicy(),
  });
}

function restoreResumePosition(video: HTMLVideoElement, startPosition: number): void {
  if (startPosition > 0) video.currentTime = startPosition;
}

function watchErrors(
  hls: Hls,
  hlsClass: typeof Hls,
  { onRetry, onFatal }: Pick<AttachHlsOptions, 'onRetry' | 'onFatal'>,
): void {
  hls.on(hlsClass.Events.ERROR, (_event, data: ErrorData) => {
    if (data.fatal) {
      onFatal?.(new Error(data.details ?? 'HLS playback failed'));
      return;
    }
    onRetry?.();
  });
}

export async function attachHlsPlaylist({
  video,
  playlistUrl,
  startPosition,
  onRetry,
  onFatal,
}: AttachHlsOptions): Promise<HlsAttachment> {
  const module = await import('hls.js');
  const HlsClass: typeof Hls = module.default;
  if (!HlsClass.isSupported()) throw new Error('HLS is not supported by this browser.');

  const hls = new HlsClass(hlsConfig(startPosition) as HlsConfig);
  hls.on(HlsClass.Events.MANIFEST_PARSED, () => restoreResumePosition(video, startPosition));
  watchErrors(hls, HlsClass, { onRetry, onFatal });
  hls.attachMedia(video);
  hls.loadSource(playlistUrl);

  return {
    destroy() {
      hls.destroy();
      video.removeAttribute('src');
      video.load();
    },
  };
}
