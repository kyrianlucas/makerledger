import { Component, ElementRef, OnDestroy, OnInit, computed, inject, input, signal } from '@angular/core';
import { ReportGrouping, TimePoint } from '../../core/api.models';
import { formatCad } from '../../core/format';
import { axisLabel, formatAxisMoney, labelStride, niceTicks, periodLabel, separateLabels } from './chart-math';

const Margin = { top: 12, right: 92, bottom: 30, left: 56 };
const Height = 280; // includes the x-axis labels, so the card never needs its own scrollbar

interface Series {
  key: 'revenue' | 'profit';
  name: string;
  value: (p: TimePoint) => number;
}

const AllSeries: Series[] = [
  { key: 'revenue', name: 'Revenue', value: (p) => p.totals.revenueCad },
  { key: 'profit', name: 'True profit', value: (p) => p.totals.profitCad },
];

/**
 * Revenue vs true profit over time: two lines on ONE money axis (both are CAD, so they share a scale).
 *
 * Reading it:
 *  - the gap between the lines is what Etsy fees, materials and postage took;
 *  - hover (or focus and use the arrow keys) to see the exact numbers for a month/week/day.
 * Every number is also in the table view the dashboard offers next to the chart.
 */
@Component({
  selector: 'app-profit-chart',
  template: `
    <ul class="legend" aria-hidden="true">
      @for (s of series; track s.key) {
        <li><span class="key key--{{ s.key }}"></span>{{ s.name }}</li>
      }
    </ul>

    <div class="plot">
      <svg
        [attr.width]="width()"
        [attr.height]="height"
        role="img"
        tabindex="0"
        [attr.aria-label]="summary()"
        (pointermove)="onPointer($event)"
        (pointerleave)="active.set(null)"
        (focus)="active.set(points().length - 1)"
        (blur)="active.set(null)"
        (keydown)="onKey($event)"
      >
        @if (layout(); as l) {
          @for (t of l.ticks; track t.value) {
            <line class="grid" [class.baseline]="t.value === 0" [attr.x1]="left" [attr.x2]="l.right" [attr.y1]="t.y" [attr.y2]="t.y" />
            <text class="tick" [attr.x]="left - 8" [attr.y]="t.y" text-anchor="end" dominant-baseline="middle">{{ t.label }}</text>
          }
          @for (x of l.xLabels; track x.index) {
            <text class="tick" [attr.x]="x.x" [attr.y]="height - 8" text-anchor="middle">{{ x.label }}</text>
          }

          @for (s of l.lines; track s.key) {
            <path class="line line--{{ s.key }}" [attr.d]="s.path" />
            @if (points().length === 1) {
              <circle class="marker marker--{{ s.key }}" [attr.cx]="l.xs[0]" [attr.cy]="s.ys[0]" r="4" />
            }
            <!-- Direct label at the line's end, in text colour, keyed by a short stroke of the series colour. -->
            <line class="key-stroke line--{{ s.key }}" [attr.x1]="l.right + 8" [attr.x2]="l.right + 20" [attr.y1]="s.labelY" [attr.y2]="s.labelY" />
            <text class="end-label" [attr.x]="l.right + 24" [attr.y]="s.labelY" dominant-baseline="middle">{{ s.name }}</text>
          }

          @if (active() !== null) {
            <line class="crosshair" [attr.x1]="l.xs[active()!]" [attr.x2]="l.xs[active()!]" [attr.y1]="top" [attr.y2]="height - bottom" />
            @for (s of l.lines; track s.key) {
              <circle class="marker marker--{{ s.key }}" [attr.cx]="l.xs[active()!]" [attr.cy]="s.ys[active()!]" r="4.5" />
            }
          }
        }
      </svg>

      @if (tooltip(); as tip) {
        <div class="tooltip" [style.left.px]="tip.left" aria-hidden="true">
          <div class="tooltip__title">{{ tip.title }}</div>
          @for (row of tip.rows; track row.key) {
            <div class="tooltip__row">
              <span class="key key--{{ row.key }}"></span><strong>{{ row.value }}</strong><span>{{ row.name }}</span>
            </div>
          }
          <div class="tooltip__row muted"><span class="key"></span><strong>{{ tip.orders }}</strong><span>orders</span></div>
        </div>
      }
      <!-- Screen readers hear the same readout when the arrow keys move along the chart. -->
      <div class="sr-only" aria-live="polite">{{ spoken() }}</div>
    </div>
  `,
  styles: `
    :host {
      display: block;
      --series-revenue: #257de0;
      --series-profit: #f47230;
      --grid: #e7e7e7;
      --axis: #c2c2c2;
    }
    .legend {
      display: flex;
      gap: 1rem;
      list-style: none;
      margin: 0 0 0.5rem;
      padding: 0;
      font-size: 0.85rem;
      color: var(--ink-soft);
    }
    .legend li {
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
    }
    .key {
      display: inline-block;
      width: 14px;
      height: 2px;
      border-radius: 1px;
    }
    .key--revenue {
      background: var(--series-revenue);
    }
    .key--profit {
      background: var(--series-profit);
    }
    .plot {
      position: relative;
    }
    svg {
      display: block;
      overflow: visible;
      font: inherit;
    }
    svg:focus-visible {
      outline: 2px solid var(--jade-600);
      outline-offset: 4px;
      border-radius: 4px;
    }
    .grid {
      stroke: var(--grid);
      stroke-width: 1;
    }
    .grid.baseline {
      stroke: var(--axis);
    }
    .tick {
      font-size: 11px;
      fill: var(--ink-soft);
      font-variant-numeric: tabular-nums;
    }
    .end-label {
      font-size: 12px;
      fill: var(--ink);
    }
    .line {
      fill: none;
      stroke-width: 2;
      stroke-linejoin: round;
      stroke-linecap: round;
    }
    .key-stroke {
      stroke-width: 2;
      stroke-linecap: round;
    }
    .line--revenue {
      stroke: var(--series-revenue);
    }
    .line--profit {
      stroke: var(--series-profit);
    }
    .crosshair {
      stroke: var(--axis);
      stroke-width: 1;
    }
    .marker {
      stroke: #fff; /* 2px surface ring keeps overlapping markers apart */
      stroke-width: 2;
    }
    .marker--revenue {
      fill: var(--series-revenue);
    }
    .marker--profit {
      fill: var(--series-profit);
    }
    .tooltip {
      position: absolute;
      top: 0;
      pointer-events: none;
      background: #fff;
      border: 1px solid rgb(11 11 11 / 10%);
      border-radius: 8px;
      box-shadow: var(--shadow);
      padding: 0.5rem 0.65rem;
      font-size: 0.82rem;
      min-width: 170px;
      z-index: 2;
    }
    .tooltip__title {
      font-weight: 600;
      margin-bottom: 0.25rem;
    }
    .tooltip__row {
      display: flex;
      align-items: center;
      gap: 0.45rem;
    }
    .tooltip__row strong {
      font-variant-numeric: tabular-nums;
    }
  `,
})
export class ProfitChart implements OnInit, OnDestroy {
  readonly points = input.required<TimePoint[]>();
  readonly groupBy = input<ReportGrouping>('Month');

  protected readonly series = AllSeries;
  protected readonly height = Height;
  protected readonly top = Margin.top;
  protected readonly bottom = Margin.bottom;
  protected readonly left = Margin.left;

  protected readonly width = signal(640);
  protected readonly active = signal<number | null>(null);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private resizeObserver?: ResizeObserver;

  /** Everything needed to draw, recomputed only when the data or the width changes. */
  protected readonly layout = computed(() => {
    const points = this.points();
    const width = this.width();
    if (points.length === 0) return null;

    const right = Math.max(Margin.left + 40, width - Margin.right);
    const plotWidth = right - Margin.left;
    const plotBottom = Height - Margin.bottom;

    const values = points.flatMap((p) => AllSeries.map((s) => s.value(p)));
    const ticks = niceTicks(Math.min(0, ...values), Math.max(0, ...values));
    const lo = ticks[0];
    const hi = ticks[ticks.length - 1];
    const y = (v: number) => plotBottom - ((v - lo) / (hi - lo || 1)) * (plotBottom - Margin.top);

    const xs = points.map((_, i) => (points.length === 1 ? Margin.left + plotWidth / 2 : Margin.left + (i / (points.length - 1)) * plotWidth));

    const lines = AllSeries.map((s) => {
      const ys = points.map((p) => y(s.value(p)));
      return { key: s.key, name: s.name, ys, path: ys.map((yy, i) => `${i === 0 ? 'M' : 'L'}${xs[i].toFixed(1)},${yy.toFixed(1)}`).join(' ') };
    });
    // Keep the end labels apart, and inside the plot: if pushing them apart sends one below the bottom, lift them all.
    const separated = separateLabels(
      lines.map((l) => l.ys[l.ys.length - 1]),
      14,
    );
    const overflow = Math.max(0, Math.max(...separated) - (plotBottom - 4));
    const labelYs = separated.map((v) => v - overflow);

    const stride = labelStride(points.length, plotWidth);
    const xLabels = points
      .map((p, index) => ({ index, x: xs[index], label: axisLabel(p.periodStart, this.groupBy()) }))
      .filter((l) => (points.length - 1 - l.index) % stride === 0); // count back from the newest, so it's always labelled

    return {
      right,
      xs,
      ticks: ticks.map((value) => ({ value, y: y(value), label: formatAxisMoney(value) })),
      xLabels,
      lines: lines.map((l, i) => ({ ...l, labelY: labelYs[i] })),
    };
  });

  protected readonly tooltip = computed(() => {
    const index = this.active();
    const layout = this.layout();
    if (index === null || !layout) return null;

    const point = this.points()[index];
    const boxWidth = 190;
    const x = layout.xs[index];
    const left = x + 12 + boxWidth > this.width() ? x - 12 - boxWidth : x + 12;
    return {
      left,
      title: periodLabel(point.periodStart, this.groupBy()),
      rows: AllSeries.map((s) => ({ key: s.key, name: s.name, value: formatCad(s.value(point)) })),
      orders: point.totals.orders,
    };
  });

  protected readonly spoken = computed(() => {
    const tip = this.tooltip();
    return tip ? `${tip.title}: ${tip.rows.map((r) => `${r.name} ${r.value}`).join(', ')}, ${tip.orders} orders.` : '';
  });

  /** What a screen reader announces for the chart as a whole (the table view has every number). */
  protected readonly summary = computed(() => {
    const points = this.points();
    if (points.length === 0) return 'Revenue and profit chart: no data.';
    const revenue = points.reduce((sum, p) => sum + p.totals.revenueCad, 0);
    const profit = points.reduce((sum, p) => sum + p.totals.profitCad, 0);
    return (
      `Line chart of revenue and true profit over ${points.length} periods, ` +
      `${periodLabel(points[0].periodStart, this.groupBy())} to ${periodLabel(points[points.length - 1].periodStart, this.groupBy())}. ` +
      `Total revenue ${formatCad(revenue)}, total profit ${formatCad(profit)}. Use the left and right arrow keys to read each period.`
    );
  });

  ngOnInit(): void {
    const element = this.host.nativeElement;
    this.width.set(element.clientWidth || 640);
    if (typeof ResizeObserver !== 'undefined') {
      this.resizeObserver = new ResizeObserver(([entry]) => this.width.set(Math.floor(entry.contentRect.width) || 640));
      this.resizeObserver.observe(element);
    }
  }

  ngOnDestroy(): void {
    this.resizeObserver?.disconnect();
  }

  /** The crosshair snaps to the nearest period: you aim at a date, not at a 2px line. */
  protected onPointer(event: PointerEvent): void {
    const layout = this.layout();
    if (!layout) return;
    const x = event.clientX - (event.currentTarget as SVGElement).getBoundingClientRect().left;
    let nearest = 0;
    layout.xs.forEach((px, i) => {
      if (Math.abs(px - x) < Math.abs(layout.xs[nearest] - x)) nearest = i;
    });
    this.active.set(nearest);
  }

  protected onKey(event: KeyboardEvent): void {
    const last = this.points().length - 1;
    const current = this.active() ?? last;
    const next = { ArrowLeft: current - 1, ArrowRight: current + 1, Home: 0, End: last }[event.key];
    if (next === undefined) return;
    event.preventDefault();
    this.active.set(Math.min(last, Math.max(0, next)));
  }
}
