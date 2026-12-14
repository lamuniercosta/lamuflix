import { describe, expect, it, vi } from 'vitest';
import {
  INITIAL_ROW_COUNT,
  REVEAL_STEP,
  SCROLL_THROTTLE_MS,
  SENTINEL_MARGIN_PX,
  SENTINEL_ROOT_MARGIN,
  createRevealController,
  hasUnrevealedRows,
  isSentinelWithinRevealMargin,
  nextVisibleCount,
} from './forYouReveal';

describe('forYouReveal constants', () => {
  it('carries the ticket-fixed reveal values', () => {
    expect(INITIAL_ROW_COUNT).toBe(8);
    expect(REVEAL_STEP).toBe(6);
    expect(SENTINEL_MARGIN_PX).toBe(600);
    expect(SCROLL_THROTTLE_MS).toBe(200);
  });

  it('builds the observer root margin from the sentinel margin', () => {
    expect(SENTINEL_ROOT_MARGIN).toBe(`0px 0px ${SENTINEL_MARGIN_PX}px 0px`);
  });
});

describe('nextVisibleCount', () => {
  it('reveals one step from the initial count', () => {
    expect(nextVisibleCount(INITIAL_ROW_COUNT, 20)).toBe(INITIAL_ROW_COUNT + REVEAL_STEP);
  });

  it('caps the reveal at the total row count', () => {
    expect(nextVisibleCount(14, 20)).toBe(20);
    expect(nextVisibleCount(20, 20)).toBe(20);
  });

  it('shows every row when the total is under the initial count', () => {
    expect(nextVisibleCount(INITIAL_ROW_COUNT, 5)).toBe(5);
    expect(hasUnrevealedRows(INITIAL_ROW_COUNT, 5)).toBe(false);
  });

  it('reports unrevealed rows only while the visible count is below the total', () => {
    expect(hasUnrevealedRows(INITIAL_ROW_COUNT, INITIAL_ROW_COUNT + 1)).toBe(true);
    expect(
      hasUnrevealedRows(INITIAL_ROW_COUNT + REVEAL_STEP, INITIAL_ROW_COUNT + REVEAL_STEP),
    ).toBe(false);
  });
});

describe('isSentinelWithinRevealMargin', () => {
  it('treats a sentinel at the viewport plus the margin as within reach', () => {
    const viewportHeight = 800;
    expect(isSentinelWithinRevealMargin(viewportHeight + SENTINEL_MARGIN_PX, viewportHeight)).toBe(
      true,
    );
    expect(isSentinelWithinRevealMargin(0, viewportHeight)).toBe(true);
  });

  it('treats a sentinel beyond the margin as out of reach', () => {
    const viewportHeight = 800;
    expect(
      isSentinelWithinRevealMargin(viewportHeight + SENTINEL_MARGIN_PX + 1, viewportHeight),
    ).toBe(false);
  });
});

describe('createRevealController', () => {
  it('reveals exactly one step per trigger', async () => {
    const onReveal = vi.fn();
    const controller = createRevealController(onReveal);

    expect(controller.reveal(INITIAL_ROW_COUNT, 20)).toBe(true);

    expect(onReveal).toHaveBeenCalledTimes(1);
    expect(onReveal).toHaveBeenCalledWith(INITIAL_ROW_COUNT + REVEAL_STEP);
    await Promise.resolve();
  });

  it('does not reveal twice while one reveal is in flight', async () => {
    const onReveal = vi.fn();
    const controller = createRevealController(onReveal);

    expect(controller.reveal(INITIAL_ROW_COUNT, 20)).toBe(true);
    expect(controller.reveal(INITIAL_ROW_COUNT, 20)).toBe(false);
    expect(controller.isInFlight()).toBe(true);

    expect(onReveal).toHaveBeenCalledTimes(1);
    await Promise.resolve();
    expect(controller.isInFlight()).toBe(false);
  });

  it('re-arms after a reveal while unrevealed rows remain', async () => {
    const onReveal = vi.fn();
    const controller = createRevealController(onReveal);

    controller.reveal(INITIAL_ROW_COUNT, 20);
    await Promise.resolve();

    expect(controller.reveal(INITIAL_ROW_COUNT + REVEAL_STEP, 20)).toBe(true);
    expect(onReveal).toHaveBeenLastCalledWith(INITIAL_ROW_COUNT + 2 * REVEAL_STEP);
    await Promise.resolve();
  });

  it('stops re-arming at exhaustion', async () => {
    const onReveal = vi.fn();
    const controller = createRevealController(onReveal);

    controller.reveal(14, 20);
    await Promise.resolve();

    expect(controller.reveal(20, 20)).toBe(false);
    expect(onReveal).toHaveBeenCalledTimes(1);
    await Promise.resolve();
  });

  it('does not reveal past an under-initial total', async () => {
    const onReveal = vi.fn();
    const controller = createRevealController(onReveal);

    expect(controller.reveal(INITIAL_ROW_COUNT, 5)).toBe(false);
    expect(onReveal).not.toHaveBeenCalled();
    await Promise.resolve();
  });
});
