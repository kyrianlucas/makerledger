import { ProductMargin } from '../../core/api.models';
import { affectsDashboard, periodRange } from '../../features/dashboard/dashboard.page';
import { addDays, axisLabel, formatAxisMoney, labelStride, niceTicks, periodLabel, separateLabels, startOfMonth } from './chart-math';
import { marginRows } from './margin-bars';

describe('niceTicks', () => {
  it('uses round steps that cover the data', () => {
    expect(niceTicks(0, 1388)).toEqual([0, 500, 1000, 1500]);
    expect(niceTicks(0, 92)).toEqual([0, 25, 50, 75, 100]);
  });

  it('includes 0 when values go negative (a month that lost money)', () => {
    const ticks = niceTicks(-120, 900);
    expect(ticks).toContain(0);
    expect(ticks[0]).toBeLessThanOrEqual(-120);
    expect(ticks[ticks.length - 1]).toBeGreaterThanOrEqual(900);
  });

  it('copes with an all-zero range', () => {
    expect(niceTicks(0, 0)).toEqual([0, 1]);
  });
});

describe('axis and period labels', () => {
  it('keeps money labels short', () => {
    expect(formatAxisMoney(0)).toBe('$0');
    expect(formatAxisMoney(500)).toBe('$500');
    expect(formatAxisMoney(1500)).toBe('$1.5k');
    expect(formatAxisMoney(2000)).toBe('$2k');
    expect(formatAxisMoney(-250)).toBe('-$250');
  });

  it('never shifts a date to the day before, whatever the time zone', () => {
    expect(axisLabel('2026-03-01', 'Month')).toBe('Mar');
    expect(periodLabel('2026-03-01', 'Month')).toBe('March 2026');
    expect(periodLabel('2026-03-02', 'Week')).toContain('Mar 2, 2026');
  });

  it('shows fewer x labels when space is tight', () => {
    expect(labelStride(12, 700)).toBe(1);
    expect(labelStride(30, 600)).toBe(3);
  });

  it('pushes overlapping end labels apart but keeps their order', () => {
    expect(separateLabels([100, 105], 14)).toEqual([100, 114]);
    expect(separateLabels([105, 100], 14)).toEqual([114, 100]);
    expect(separateLabels([10, 80], 14)).toEqual([10, 80]);
  });
});

describe('dashboard periods', () => {
  it('works out the dates for each choice', () => {
    expect(periodRange('12m', '2026-12-18')).toMatchObject({ from: '2026-01-01', to: '2026-12-18', groupBy: 'Month' });
    expect(periodRange('year', '2026-12-18')).toMatchObject({ from: '2026-01-01', groupBy: 'Month' });
    expect(periodRange('90d', '2026-12-18')).toMatchObject({ from: '2026-09-20', groupBy: 'Week' });
    expect(periodRange('30d', '2026-12-18')).toMatchObject({ from: '2026-11-19', groupBy: 'Day' });
  });

  it('date helpers cross month and year ends', () => {
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
    expect(startOfMonth('2026-02-15', 11)).toBe('2025-03-01');
  });

  it('reloads only for changes that affect what is shown', () => {
    expect(affectsDashboard({ shopId: 1, area: 'Orders' }, 1, false)).toBe(true);
    expect(affectsDashboard({ shopId: 2, area: 'Orders' }, 1, false)).toBe(false);
    expect(affectsDashboard({ shopId: 2, area: 'Orders' }, 1, true)).toBe(true);
    expect(affectsDashboard('reconnected', 1, false)).toBe(true);
  });
});

describe('marginRows', () => {
  const product = (id: number | null, margin: number, revenue = 100): ProductMargin => ({
    productId: id,
    shopId: 1,
    name: `P${id}`,
    sku: null,
    totals: { orders: 1, unitsSold: 1, revenueCad: revenue, feesCad: 0, materialsCad: 0, postageCad: 0, profitCad: margin, marginPercent: margin },
  });

  it('ranks best first and leaves out unmatched items and products with no sales', () => {
    const rows = marginRows([product(1, 40), product(null, 99), product(2, 70), product(3, 10, 0)]);
    expect(rows.map((r) => r.product?.productId)).toEqual([2, 1]);
  });

  it('shows the best 5, a gap and the worst 5 when there are many', () => {
    const many = Array.from({ length: 14 }, (_, i) => product(i + 1, i * 5));
    const rows = marginRows(many);
    expect(rows).toHaveLength(11);
    expect(rows[5].gap).toBe(true);
    expect(rows[0].product?.totals.marginPercent).toBe(65);
    expect(rows[10].product?.totals.marginPercent).toBe(0);
  });
});
