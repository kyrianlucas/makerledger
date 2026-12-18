/** Formatting helpers. Everything uses en-CA so money reads "$1,234.56" and dates "2026-12-17". */

const cad = new Intl.NumberFormat('en-CA', { style: 'currency', currency: 'CAD' });

export function formatCad(amount: number | null | undefined): string {
  // "+ 0" turns -0 into 0, so a zero cost shown as a deduction reads "$0.00", not "-$0.00".
  return amount === null || amount === undefined ? '-' : cad.format(amount + 0);
}

export function formatPercent(value: number | null | undefined): string {
  return value === null || value === undefined ? '-' : `${value.toFixed(2)}%`;
}

/** 0.065 -> "6.5" (for showing a fee rate in a percent box). Avoids floating-point noise like 6.500000001. */
export function rateToPercent(rate: number): number {
  return Math.round(rate * 100 * 10000) / 10000;
}

/** "6.5" -> 0.065 */
export function percentToRate(percent: number): number {
  return Math.round((percent / 100) * 1_000_000) / 1_000_000;
}

/** Today as yyyy-MM-dd in the browser's own time zone (what the user thinks "today" is). */
export function todayIso(): string {
  const now = new Date();
  const local = new Date(now.getTime() - now.getTimezoneOffset() * 60_000);
  return local.toISOString().slice(0, 10);
}

export function formatDateTime(iso: string): string {
  return new Date(iso).toLocaleString('en-CA', { dateStyle: 'medium', timeStyle: 'short' });
}
