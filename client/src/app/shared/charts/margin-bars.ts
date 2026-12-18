import { Component, computed, input } from '@angular/core';
import { ProductMargin } from '../../core/api.models';
import { formatCad, formatPercent } from '../../core/format';
import { niceTicks } from './chart-math';

export interface MarginRow {
  /** Set on the gap row between "best" and "worst" when there are too many products to show them all. */
  gap?: boolean;
  product?: ProductMargin;
}

/**
 * Products ranked by margin (true profit ÷ revenue), as horizontal bars from a 0% baseline.
 * A loss-making product's bar points left. One measure, so one colour and no legend.
 */
@Component({
  selector: 'app-margin-bars',
  template: `
    <div class="bars" role="list">
      @for (row of rows(); track $index) {
        @if (row.gap) {
          <div class="gap" role="presentation">⋯</div>
        } @else {
          @let p = row.product!;
          <div class="row" role="listitem" tabindex="0" [attr.aria-label]="describe(p)">
            <span class="name" [title]="p.name">{{ p.name }}</span>
            <span class="track">
              <span class="zero" [style.left.%]="zeroAt()"></span>
              <span
                class="bar"
                [class.bar--negative]="(p.totals.marginPercent ?? 0) < 0"
                [style.left.%]="barLeft(p)"
                [style.width.%]="barWidth(p)"
              ></span>
            </span>
            <span class="value">{{ percent(p.totals.marginPercent) }}</span>
            <span class="tooltip" aria-hidden="true">
              <strong>{{ p.name }}</strong>
              <span><b>{{ percent(p.totals.marginPercent) }}</b> margin</span>
              <span><b>{{ cad(p.totals.profitCad) }}</b> true profit</span>
              <span><b>{{ cad(p.totals.revenueCad) }}</b> revenue · {{ p.totals.unitsSold }} sold</span>
            </span>
          </div>
        }
      }
    </div>
  `,
  styles: `
    :host {
      display: block;
      --series-1: #257de0;
    }
    .row {
      position: relative;
      display: grid;
      grid-template-columns: minmax(90px, 34%) 1fr 64px;
      gap: 0.6rem;
      align-items: center;
      padding: 0.3rem 0.25rem;
      border-radius: 6px;
    }
    .row:hover,
    .row:focus-visible {
      background: var(--jade-50);
      outline: none;
    }
    .name {
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
      font-size: 0.88rem;
    }
    .track {
      position: relative;
      height: 14px;
    }
    .zero {
      position: absolute;
      top: -3px;
      bottom: -3px;
      width: 1px;
      background: #c2c2c2;
    }
    .bar {
      position: absolute;
      top: 0;
      height: 14px;
      background: var(--series-1);
      border-radius: 0 4px 4px 0; /* rounded at the data end, square at the baseline */
      min-width: 2px;
    }
    .bar--negative {
      border-radius: 4px 0 0 4px;
    }
    .row:hover .bar,
    .row:focus-visible .bar {
      filter: brightness(1.12);
    }
    .value {
      text-align: right;
      font-variant-numeric: tabular-nums;
      font-size: 0.88rem;
    }
    .gap {
      text-align: center;
      color: var(--ink-soft);
      line-height: 1;
      padding: 0.15rem 0;
    }
    .tooltip {
      display: none;
      position: absolute;
      right: 0;
      bottom: calc(100% + 4px);
      z-index: 2;
      flex-direction: column;
      gap: 0.1rem;
      background: #fff;
      border: 1px solid rgb(11 11 11 / 10%);
      border-radius: 8px;
      box-shadow: var(--shadow);
      padding: 0.5rem 0.65rem;
      font-size: 0.82rem;
      pointer-events: none;
      min-width: 200px;
    }
    .tooltip b {
      font-variant-numeric: tabular-nums;
    }
    .row:hover .tooltip,
    .row:focus-visible .tooltip {
      display: flex;
    }
  `,
})
export class MarginBars {
  readonly rows = input.required<MarginRow[]>();

  protected readonly cad = formatCad;
  protected readonly percent = formatPercent;

  /** The axis: a "nice" range covering every margin, and always 0 (the baseline). */
  private readonly domain = computed(() => {
    const margins = this.rows().flatMap((r) => (r.product ? [r.product.totals.marginPercent ?? 0] : []));
    const ticks = niceTicks(Math.min(0, ...margins), Math.max(0, ...margins), 3);
    return { lo: ticks[0], hi: ticks[ticks.length - 1] };
  });

  protected readonly zeroAt = computed(() => this.position(0));

  protected barLeft(p: ProductMargin): number {
    return Math.min(this.position(0), this.position(p.totals.marginPercent ?? 0));
  }

  protected barWidth(p: ProductMargin): number {
    return Math.abs(this.position(p.totals.marginPercent ?? 0) - this.position(0));
  }

  protected describe(p: ProductMargin): string {
    return `${p.name}: ${formatPercent(p.totals.marginPercent)} margin, ${formatCad(p.totals.profitCad)} true profit on ${formatCad(p.totals.revenueCad)} revenue, ${p.totals.unitsSold} sold.`;
  }

  /** A margin as a % position across the track. */
  private position(margin: number): number {
    const { lo, hi } = this.domain();
    return ((margin - lo) / (hi - lo || 1)) * 100;
  }
}

/**
 * Which products to show. Up to 10: all of them, best first. More: the best 5, a gap, then the worst 5.
 * Unmatched Etsy items (no product yet) are left out: their material cost is unknown, so their margin would flatter them.
 */
export function marginRows(products: ProductMargin[], max = 10): MarginRow[] {
  const ranked = products
    .filter((p) => p.productId !== null && p.totals.revenueCad > 0)
    .sort((a, b) => (b.totals.marginPercent ?? 0) - (a.totals.marginPercent ?? 0));
  if (ranked.length <= max) return ranked.map((product) => ({ product }));

  const half = Math.floor(max / 2);
  return [...ranked.slice(0, half).map((product) => ({ product })), { gap: true }, ...ranked.slice(-half).map((product) => ({ product }))];
}
