import { formatCad, formatPercent, percentToRate, rateToPercent } from './format';

describe('format helpers', () => {
  it('formats CAD money', () => {
    expect(formatCad(1234.5)).toBe('$1,234.50');
    expect(formatCad(null)).toBe('-');
    expect(formatCad(-0)).toBe('$0.00');
    expect(formatCad(-9.5)).toBe('-$9.50');
  });

  it('formats percents with two decimals', () => {
    expect(formatPercent(73.784)).toBe('73.78%');
    expect(formatPercent(null)).toBe('-');
  });

  it('turns rates into percents and back without floating-point noise', () => {
    expect(rateToPercent(0.065)).toBe(6.5);
    expect(rateToPercent(0.03)).toBe(3);
    expect(percentToRate(6.5)).toBe(0.065);
    expect(percentToRate(1.15)).toBe(0.0115);
    for (const rate of [0.065, 0.03, 0.0115, 0.15, 0.025, 0.13]) {
      expect(percentToRate(rateToPercent(rate))).toBe(rate);
    }
  });
});
