import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { DualRangeField } from './DualRangeField';

function renderField(overrides: { low?: number; high?: number } = {}) {
  const onLow = vi.fn();
  const onHigh = vi.fn();
  render(
    <DualRangeField
      min={0}
      max={10}
      step={0.1}
      low={{
        id: 'low',
        accessibleName: 'Range minimum',
        valueText: (overrides.low ?? 0).toFixed(1),
        value: overrides.low ?? 0,
        onValueChange: onLow,
      }}
      high={{
        id: 'high',
        accessibleName: 'Range maximum',
        valueText: (overrides.high ?? 10).toFixed(1),
        value: overrides.high ?? 10,
        onValueChange: onHigh,
      }}
    />,
  );
  return { onLow, onHigh };
}

describe('DualRangeField', () => {
  it('clamps the low thumb so the pair cannot cross', () => {
    const { onLow } = renderField({ low: 2, high: 5 });

    fireEvent.change(screen.getByLabelText('Range minimum'), { target: { value: '9' } });

    expect(onLow).toHaveBeenCalledWith('5');
  });

  it('clamps the high thumb so the pair cannot cross', () => {
    const { onHigh } = renderField({ low: 4, high: 8 });

    fireEvent.change(screen.getByLabelText('Range maximum'), { target: { value: '1' } });

    expect(onHigh).toHaveBeenCalledWith('4');
  });
});
