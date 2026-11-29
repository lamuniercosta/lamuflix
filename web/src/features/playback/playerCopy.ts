export const LOADING_COPY = 'Loading player…';
export const PREPARING_COPY = 'Preparing this movie. This can take a minute.';
export const ERROR_COPY = "Couldn't play this movie. Check your connection and try again.";
export const AUTOPLAY_BLOCKED_COPY = 'Playback is ready. Choose Play to start watching.';
export const ENDED_ANNOUNCEMENT = 'Playback finished.';
export const RETRY_COPY = 'Retry';
export const OPEN_LOCAL_COPY = 'Open in BS Player';
export const SPEED_LABEL = 'Playback speed';
export const SETTINGS_LABEL = 'Settings';
export const PLAYBACK_SPEEDS = [0.5, 1, 1.5, 2] as const;
export const PLAYBACK_RATE_OPTIONS = [0.5, 0.75, 1, 1.25, 1.5, 1.75, 2] as const;
export const VOLUME_BOOST_LABEL = 'Volume boost';
export const RESET_BOOST_COPY = 'Reset boost';
export const BOOST_MIN_PERCENT = 100;
export const BOOST_MAX_PERCENT = 300;
export const BOOST_STEP_PERCENT = 1;
export const BOOST_VALUE_SUFFIX = '%';

export function boostValueText(percent: number): string {
  return `${percent}${BOOST_VALUE_SUFFIX}`;
}

export function boostPendingText(percent: number): string {
  return `${boostValueText(percent)} boost saved. Use ${VOLUME_BOOST_LABEL} to activate.`;
}

export type PlaybackSpeed = (typeof PLAYBACK_SPEEDS)[number];

export function playbackRateLabel(rate: number): string {
  return rate === 1 ? '1x (Normal)' : `${rate}x`;
}

export function playerRegionLabel(title: string): string {
  return `Movie player: ${title}`;
}

export function playLabel(title: string): string {
  return `Play ${title} in browser`;
}

export function retryLabel(title: string): string {
  return `Retry playing ${title} from the beginning`;
}

export function openLocalLabel(title: string): string {
  return `Open ${title} in BS Player (local playback)`;
}
