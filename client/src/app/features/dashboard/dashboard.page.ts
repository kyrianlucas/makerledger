import { DatePipe } from '@angular/common';
import { Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { debounceTime, filter } from 'rxjs';
import { ProductMarginReport, ReportGrouping, StockAlert, SummaryReport, TimeSeriesReport } from '../../core/api.models';
import { ApiService, ReportRange } from '../../core/api.service';
import { describeError } from '../../core/errors';
import { formatCad, formatPercent, todayIso } from '../../core/format';
import { DataChanged, LiveService } from '../../core/live.service';
import { ShopContext } from '../../core/shop-context.service';
import { addDays, periodLabel, startOfMonth } from '../../shared/charts/chart-math';
import { MarginBars, marginRows } from '../../shared/charts/margin-bars';
import { ProfitChart } from '../../shared/charts/profit-chart';
import { NoShop } from '../../shared/no-shop';

export type PeriodKey = '12m' | 'year' | '90d' | '30d';

/** The period choices, and the dates and grouping each one means (relative to `today`). */
export function periodRange(key: PeriodKey, today: string): { from: string; to: string; groupBy: ReportGrouping; label: string } {
  switch (key) {
    case 'year':
      return { from: `${today.slice(0, 4)}-01-01`, to: today, groupBy: 'Month', label: 'This year, by month' };
    case '90d':
      return { from: addDays(today, -89), to: today, groupBy: 'Week', label: 'Last 90 days, by week' };
    case '30d':
      return { from: addDays(today, -29), to: today, groupBy: 'Day', label: 'Last 30 days, by day' };
    default:
      return { from: startOfMonth(today, 11), to: today, groupBy: 'Month', label: 'Last 12 months, by month' };
  }
}

/** Does a live "something changed" message affect what the dashboard shows? */
export function affectsDashboard(change: DataChanged | 'reconnected', shopId: number, allShops: boolean): boolean {
  // After a reconnect we may have missed messages, so always reload.
  return change === 'reconnected' || allShops || change.shopId === shopId;
}

/**
 * The live dashboard: headline numbers, revenue vs true profit over time, best and worst products by margin,
 * and what's running low. It reloads by itself when the live connection says something changed.
 */
@Component({
  selector: 'app-dashboard-page',
  imports: [RouterLink, DatePipe, NoShop, ProfitChart, MarginBars],
  templateUrl: './dashboard.page.html',
  styles: `
    .filters {
      display: flex;
      flex-wrap: wrap;
      gap: 0.75rem;
      align-items: center;
    }
    .filters select {
      width: auto;
    }
    .chart-head {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
      align-items: baseline;
      justify-content: space-between;
      margin-bottom: 0.75rem;
    }
    .chart-head h2 {
      margin: 0;
    }
    .two-col {
      display: grid;
      gap: 1.25rem;
      grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
      align-items: start;
    }
    @media (max-width: 900px) {
      .two-col {
        grid-template-columns: 1fr;
      }
    }
    .tiles {
      margin-bottom: 1.25rem;
    }
    .tiles .card {
      margin-bottom: 0;
    }
    .updated {
      font-size: 0.8rem;
    }
  `,
})
export class DashboardPage {
  protected readonly shops = inject(ShopContext);
  protected readonly live = inject(LiveService);
  private readonly api = inject(ApiService);

  protected readonly allShops = signal(false);
  protected readonly period = signal<PeriodKey>('12m');
  protected readonly showTable = signal(false);

  protected readonly summary = signal<SummaryReport | null>(null);
  protected readonly series = signal<TimeSeriesReport | null>(null);
  protected readonly margins = signal<ProductMarginReport | null>(null);
  protected readonly alerts = signal<StockAlert[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly updatedAt = signal<Date | null>(null);

  protected readonly cad = formatCad;
  protected readonly percent = formatPercent;
  protected readonly periodLabelOf = periodLabel;

  protected readonly range = computed(() => periodRange(this.period(), todayIso()));
  protected readonly rows = computed(() => marginRows(this.margins()?.products ?? []));
  protected readonly hasOrders = computed(() => (this.summary()?.totals.orders ?? 0) > 0);

  private loadToken = 0;

  constructor() {
    // Reload whenever the shop, the "all shops" box or the period changes.
    effect(() => {
      const shop = this.shops.selected();
      const all = this.allShops();
      const range = this.range();
      if (shop) untracked(() => void this.load(shop.id, all, range));
    });

    // Live: reload when something that affects these numbers was saved (here or in another tab).
    // debounceTime groups a burst of changes (e.g. saving a recipe, then a count) into one reload.
    inject(LiveService)
      .changes.pipe(
        filter((change) => {
          const shop = this.shops.selected();
          return !!shop && affectsDashboard(change, shop.id, this.allShops());
        }),
        debounceTime(400),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => {
        const shop = this.shops.selected();
        if (shop) void this.load(shop.id, this.allShops(), this.range(), true);
      });
  }

  protected setPeriod(event: Event): void {
    this.period.set((event.target as HTMLSelectElement).value as PeriodKey);
  }

  private async load(shopId: number, allShops: boolean, range: ReturnType<typeof periodRange>, quiet = false): Promise<void> {
    const token = ++this.loadToken; // if settings change quickly, ignore the older, slower answer
    const scope: ReportRange = { shopId: allShops ? null : shopId, from: range.from, to: range.to };
    if (!quiet) this.loading.set(true);
    this.error.set(null);
    try {
      const [summary, series, margins, alerts] = await Promise.all([
        this.api.summary(scope),
        this.api.profitOverTime(scope, range.groupBy),
        this.api.productMargins(scope),
        this.api.stockAlerts(shopId),
      ]);
      if (token !== this.loadToken) return;
      this.summary.set(summary);
      this.series.set(series);
      this.margins.set(margins);
      this.alerts.set(alerts);
      this.updatedAt.set(new Date());
    } catch (error) {
      if (token === this.loadToken) this.error.set(describeError(error));
    } finally {
      if (token === this.loadToken) this.loading.set(false);
    }
  }
}
