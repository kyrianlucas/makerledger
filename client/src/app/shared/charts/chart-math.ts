import { ReportGrouping } from '../../core/api.models';

/**
 * Small, pure helpers for drawing charts. No Angular here, so they're easy to unit-test.
 */

/**
 * "Nice" axis ticks: round numbers (0, 500, 1000, ...) that cover [min, max].
 * Always includes 0 when the range crosses it, so bars and the baseline line up.
 */
export function niceTicks(min: number, max: number, targetCount = 5): number[] {
  if (!Number.isFinite(min) || !Number.isFinite(max)) return [0, 1];
  if (min === max) {
    if (min === 0) return [0, 1];
    [min, max] = min > 0 ? [0, max] : [min, 0];
  }

  const rawStep = (max - min) / Math.max(1, targetCount - 1);
  const magnitude = 10 ** Math.floor(Math.log10(rawStep));
  const step = [1, 2, 2.5, 5, 10].map((m) => m * magnitude).find((s) => s >= rawStep) ?? 10 * magnitude;

  const first = Math.floor(min / step) * step;
  const last = Math.ceil(max / step) * step;
  const ticks: number[] = [];
  for (let value = first; value <= last + step / 2; value += step) {
    ticks.push(Math.round(value / step) * step + 0); // "+ 0" turns -0 into 0
  }
  return ticks;
}

/** Axis money labels stay short: $0, $500, $1.5k, $12k. */
export function formatAxisMoney(value: number): string {
  const sign = value < 0 ? '-' : '';
  const abs = Math.abs(value);
  if (abs >= 1000) {
    const thousands = abs / 1000;
    return `${sign}$${Number.isInteger(thousands) ? thousands : thousands.toFixed(1)}k`;
  }
  return `${sign}$${Math.round(abs)}`;
}

const monthShort = new Intl.DateTimeFormat('en-CA', { month: 'short', timeZone: 'UTC' });
const monthYear = new Intl.DateTimeFormat('en-CA', { month: 'long', year: 'numeric', timeZone: 'UTC' });
const dayMonth = new Intl.DateTimeFormat('en-CA', { month: 'short', day: 'numeric', timeZone: 'UTC' });
const fullDay = new Intl.DateTimeFormat('en-CA', { dateStyle: 'medium', timeZone: 'UTC' });

/** "2026-03-01" as a date at midnight UTC, so time zones never shift it to the day before. */
function utc(iso: string): Date {
  return new Date(`${iso}T00:00:00Z`);
}

/** Short label under the x-axis: "Mar" for months, "Mar 2" for weeks and days. */
export function axisLabel(periodStart: string, groupBy: ReportGrouping): string {
  return groupBy === 'Month' ? monthShort.format(utc(periodStart)) : dayMonth.format(utc(periodStart));
}

/** Full label in tooltips and tables: "March 2026", "Week of Mar 2, 2026", "Mar 2, 2026". */
export function periodLabel(periodStart: string, groupBy: ReportGrouping): string {
  switch (groupBy) {
    case 'Month':
      return monthYear.format(utc(periodStart));
    case 'Week':
      return `Week of ${fullDay.format(utc(periodStart))}`;
    default:
      return fullDay.format(utc(periodStart));
  }
}

/** yyyy-MM-dd plus a number of days (negative goes back). */
export function addDays(iso: string, days: number): string {
  const date = utc(iso);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

/** The 1st of the month, `monthsBack` months before the month of `iso`. */
export function startOfMonth(iso: string, monthsBack = 0): string {
  const date = utc(iso);
  return new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth() - monthsBack, 1)).toISOString().slice(0, 10);
}

/**
 * Pushes labels apart vertically so they never overlap (e.g. "Revenue" and "Profit" at the right end of the lines).
 * Takes the wanted y positions, returns positions at least `gap` apart, keeping the order.
 */
export function separateLabels(wanted: number[], gap: number): number[] {
  const order = wanted.map((y, i) => ({ y, i })).sort((a, b) => a.y - b.y);
  for (let k = 1; k < order.length; k++) {
    if (order[k].y - order[k - 1].y < gap) order[k].y = order[k - 1].y + gap;
  }
  const result = [...wanted];
  for (const { y, i } of order) result[i] = y;
  return result;
}

/** Which x-axis labels to show so they don't collide: every k-th one, always including the last. */
export function labelStride(count: number, plotWidth: number, minSpacing = 56): number {
  if (count <= 1) return 1;
  return Math.max(1, Math.ceil(count / Math.max(1, Math.floor(plotWidth / minSpacing))));
}
