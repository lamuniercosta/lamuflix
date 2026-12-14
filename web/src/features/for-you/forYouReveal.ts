export const INITIAL_ROW_COUNT = 8;
export const REVEAL_STEP = 6;
export const SENTINEL_MARGIN_PX = 600;
export const SCROLL_THROTTLE_MS = 200;

export const SENTINEL_ROOT_MARGIN = `0px 0px ${SENTINEL_MARGIN_PX}px 0px`;

export function nextVisibleCount(visibleCount: number, totalCount: number): number {
  return Math.min(totalCount, visibleCount + REVEAL_STEP);
}

export function hasUnrevealedRows(visibleCount: number, totalCount: number): boolean {
  return Math.min(visibleCount, totalCount) < totalCount;
}

export function isSentinelWithinRevealMargin(sentinelTop: number, viewportHeight: number): boolean {
  return sentinelTop <= viewportHeight + SENTINEL_MARGIN_PX;
}

export interface RevealController {
  reveal: (visibleCount: number, totalCount: number) => boolean;
  isInFlight: () => boolean;
}

export function createRevealController(
  onReveal: (nextVisibleCount: number) => void,
): RevealController {
  let inFlight = false;
  return {
    reveal(visibleCount, totalCount) {
      if (inFlight || !hasUnrevealedRows(visibleCount, totalCount)) {
        return false;
      }
      inFlight = true;
      onReveal(nextVisibleCount(visibleCount, totalCount));
      queueMicrotask(() => {
        inFlight = false;
      });
      return true;
    },
    isInFlight() {
      return inFlight;
    },
  };
}
