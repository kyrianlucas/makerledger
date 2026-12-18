import { Component, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { StockAlert, SummaryReport } from '../../core/api.models';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/errors';
import { formatCad, formatPercent } from '../../core/format';
import { ShopContext } from '../../core/shop-context.service';
import { NoShop } from '../../shared/no-shop';

/**
 * Headline numbers for the last 12 months and what's running low.
 * (Phase 8 adds the revenue-vs-profit chart, best/worst products and live updates.)
 */
@Component({
  selector: 'app-dashboard-page',
  imports: [RouterLink, NoShop],
  template: `
    <div class="page">
      @if (!shops.selected()) {
        <app-no-shop />
      } @else {
        <div class="page-header">
          <div>
            <h1>Dashboard</h1>
            <p class="muted">Last 12 months · all amounts in CAD</p>
          </div>
          <label class="checkbox">
            <input type="checkbox" [checked]="allShops()" (change)="allShops.set(!allShops())" />
            All my shops combined
          </label>
        </div>

        @if (error()) {
          <div class="notice error" role="alert">{{ error() }}</div>
        }

        @if (summary(); as s) {
          @for (warning of s.scope.warnings; track warning) {
            <div class="notice warning">{{ warning }}</div>
          }
          <div class="grid">
            <div class="card stat"><div class="label">Revenue</div><div class="value">{{ cad(s.totals.revenueCad) }}</div></div>
            <div class="card stat"><div class="label">Etsy fees</div><div class="value">{{ cad(s.totals.feesCad) }}</div></div>
            <div class="card stat"><div class="label">Materials</div><div class="value">{{ cad(s.totals.materialsCad) }}</div></div>
            <div class="card stat"><div class="label">True profit</div><div class="value">{{ cad(s.totals.profitCad) }}</div></div>
            <div class="card stat"><div class="label">Margin</div><div class="value">{{ percent(s.totals.marginPercent) }}</div></div>
            <div class="card stat"><div class="label">Orders</div><div class="value">{{ s.totals.orders }}</div></div>
          </div>
          @if (s.totals.orders === 0) {
            <div class="notice">No orders yet. <a routerLink="/import">Import an Etsy CSV</a> to see your numbers.</div>
          }
        }

        <div class="card">
          <h2>Running low in {{ shops.selected()!.name }}</h2>
          @if (alerts().length === 0) {
            <p class="muted">Nothing is low. Items only warn you if they have a low-stock threshold.</p>
          } @else {
            <table>
              <thead><tr><th>Item</th><th>Type</th><th class="num">In stock</th><th class="num">Warn at</th><th></th></tr></thead>
              <tbody>
                @for (alert of alerts(); track alert.itemType + alert.itemId) {
                  <tr>
                    <td><a [routerLink]="alert.itemType === 'Product' ? '/products' : '/materials'">{{ alert.name }}</a></td>
                    <td>{{ alert.itemType }}</td>
                    <td class="num">{{ alert.quantity }} {{ alert.unit }}</td>
                    <td class="num">{{ alert.threshold }}</td>
                    <td><span class="badge" [class.low]="alert.level === 'Low'" [class.out]="alert.level === 'Out'">{{ alert.level }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          }
        </div>
      }
    </div>
  `,
})
export class DashboardPage {
  protected readonly shops = inject(ShopContext);
  private readonly api = inject(ApiService);

  protected readonly allShops = signal(false);
  protected readonly summary = signal<SummaryReport | null>(null);
  protected readonly alerts = signal<StockAlert[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly cad = formatCad;
  protected readonly percent = formatPercent;
  private loadToken = 0;

  constructor() {
    // Reload whenever the selected shop or the "all shops" box changes.
    effect(() => {
      const shop = this.shops.selected();
      const all = this.allShops();
      if (shop) untracked(() => void this.load(shop.id, all));
    });
  }

  private async load(shopId: number, allShops: boolean): Promise<void> {
    const token = ++this.loadToken; // if you switch shops quickly, ignore the older, slower answer
    this.error.set(null);
    try {
      const [summary, alerts] = await Promise.all([this.api.summary(allShops ? null : shopId), this.api.stockAlerts(shopId)]);
      if (token !== this.loadToken) return;
      this.summary.set(summary);
      this.alerts.set(alerts);
    } catch (error) {
      if (token === this.loadToken) this.error.set(describeError(error));
    }
  }
}
