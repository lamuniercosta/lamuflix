export const RECONNECT_BUDGET_MS = 90_000;
export const RECONNECT_RESET_AFTER_SECONDS = 5;

export function reconnectDelayMs(step: number): number {
  if (step <= 0) return 1000;
  if (step === 1) return 2000;
  return 4000;
}

export function playedStepSeconds(
  previousTime: number | null,
  currentTime: number,
  playbackRate: number,
): number {
  if (previousTime === null || !Number.isFinite(previousTime) || !Number.isFinite(currentTime)) {
    return 0;
  }
  const step = currentTime - previousTime;
  if (step <= 0) return 0;
  const rate = Number.isFinite(playbackRate) && playbackRate > 0 ? playbackRate : 1;
  return step > 2 * rate ? 0 : step;
}

export function reconnectPlayedReached(playedSeconds: number): boolean {
  return Number.isFinite(playedSeconds) && playedSeconds >= RECONNECT_RESET_AFTER_SECONDS;
}

export function reconnectDownBudgetReached(downMs: number, waitedMs: number): boolean {
  return downMs >= RECONNECT_BUDGET_MS || waitedMs >= RECONNECT_BUDGET_MS;
}
