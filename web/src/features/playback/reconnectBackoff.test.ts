import { describe, expect, it } from 'vitest';
import {
  RECONNECT_BUDGET_MS,
  reconnectDelayMs,
  reconnectDownBudgetReached,
  reconnectPlayedReached,
  playedStepSeconds,
} from './reconnectBackoff';

describe('reconnectBackoff', () => {
  it('waits 1 s, then 2 s, then every 4 s', () => {
    expect([0, 1, 2, 3, 10].map((step) => reconnectDelayMs(step))).toEqual([
      1000, 2000, 4000, 4000, 4000,
    ]);
  });

  it('counts only small forward steps as really played seconds', () => {
    expect(playedStepSeconds(42, 42.5, 1)).toBe(0.5);
    expect(playedStepSeconds(42, 43, 1)).toBe(1);
    expect(playedStepSeconds(42, 40, 1)).toBe(0);
    expect(playedStepSeconds(42, 47, 1)).toBe(0);
    expect(playedStepSeconds(null, 47, 1)).toBe(0);
    expect(playedStepSeconds(42, Number.NaN, 1)).toBe(0);
  });

  it('scales the largest counted step with the playback rate', () => {
    expect(playedStepSeconds(42, 44, 2)).toBe(2);
    expect(playedStepSeconds(42, 47, 2)).toBe(0);
    expect(playedStepSeconds(42, 43, 0)).toBe(1);
  });

  it('resets after 5 s really played, wherever the viewer seeked to', () => {
    expect(reconnectPlayedReached(4.9)).toBe(false);
    expect(reconnectPlayedReached(5)).toBe(true);
    expect(reconnectPlayedReached(12)).toBe(true);
  });

  it('counts only time without a working connection towards the 90 s budget', () => {
    expect(RECONNECT_BUDGET_MS).toBe(90_000);
    expect(reconnectDownBudgetReached(89_999, 0)).toBe(false);
    expect(reconnectDownBudgetReached(90_000, 0)).toBe(true);
    expect(reconnectDownBudgetReached(0, 90_000)).toBe(true);
    expect(reconnectDownBudgetReached(1000, 2000)).toBe(false);
  });
});
