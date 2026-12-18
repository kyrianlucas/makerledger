import { DatePipe } from '@angular/common';
import { Component, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ImportBatch, ImportReport } from '../../core/api.models';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/errors';
import { LiveService, describeAlert } from '../../core/live.service';
import { ShopContext } from '../../core/shop-context.service';
import { ToastService } from '../../core/toast.service';
import { NoShop } from '../../shared/no-shop';

const MaxBytes = 5 * 1024 * 1024; // same limit as the API

/** Upload an Etsy "Order Items" CSV, see exactly what happened, and look back at earlier imports. */
@Component({
  selector: 'app-import-page',
  imports: [DatePipe, RouterLink, NoShop],
  template: `
    <div class="page">
      @if (!shops.selected()) {
        <app-no-shop />
      } @else {
        <div class="page-header">
          <div>
            <h1>Import orders</h1>
            <p class="muted">
              Into <strong>{{ shops.selected()!.name }}</strong>. In Etsy: Shop Manager → Settings → Options → Download Data →
              Orders → <em>Order Items</em>.
            </p>
          </div>
        </div>

        <div
          class="card drop"
          [class.drop--over]="dragging()"
          (dragover)="onDragOver($event)"
          (dragleave)="dragging.set(false)"
          (drop)="onDrop($event)"
        >
          <p><strong>Drop the CSV here</strong> or choose it:</p>
          <input #picker type="file" accept=".csv,text/csv" (change)="onPicked(picker)" [disabled]="busy()" aria-label="Etsy CSV file" />
          <p class="hint">Safe to upload the same or overlapping files again: orders already imported are skipped, never doubled.</p>
          @if (busy()) {
            <p>Importing…</p>
          }
        </div>

        @if (error()) {
          <div class="notice error" role="alert">{{ error() }}</div>
        }

        @if (report(); as r) {
          <div class="card">
            <h2>Import report: {{ r.fileName }}</h2>
            @if (r.sameFileAlreadyImportedAt) {
              <div class="notice warning">You already imported this exact file on {{ r.sameFileAlreadyImportedAt | date: 'medium' }}.</div>
            }
            <div class="grid">
              <div class="stat"><div class="label">Orders added</div><div class="value">{{ r.ordersAdded }}</div></div>
              <div class="stat"><div class="label">Already imported (skipped)</div><div class="value">{{ r.ordersSkippedAsDuplicates }}</div></div>
              <div class="stat"><div class="label">Items added</div><div class="value">{{ r.itemsAdded }}</div></div>
              <div class="stat"><div class="label">Rows read</div><div class="value">{{ r.rowsRead }}</div></div>
            </div>

            @if (r.newStockAlerts.length > 0) {
              <h3 style="margin-top: 1rem">Now running low</h3>
              <ul>
                @for (a of r.newStockAlerts; track a.itemType + a.itemId) {
                  <li>
                    <span class="badge" [class.low]="a.level === 'Low'" [class.out]="a.level === 'Out'">{{ a.level }}</span>
                    {{ a.name }}: {{ a.quantity }} left
                  </li>
                }
              </ul>
            }

            @if (r.unmatchedItems.length > 0) {
              <h3 style="margin-top: 1rem">Items that aren't products yet</h3>
              <p class="small muted">
                They're imported (they're real sales), but have no material cost.
                <a routerLink="/products">Add them as products</a> with the same SKU so future imports match.
              </p>
              <ul>
                @for (u of r.unmatchedItems; track (u.sku ?? '') + u.itemName) {
                  <li><code>{{ u.sku ?? 'no SKU' }}</code> {{ u.itemName }} ({{ u.count }}×)</li>
                }
              </ul>
            }

            @if (r.problems.length > 0) {
              <h3 style="margin-top: 1rem">Problems ({{ r.problems.length }})</h3>
              <div class="table-wrap">
                <table>
                  <thead><tr><th>Line</th><th>Order</th><th>What happened</th></tr></thead>
                  <tbody>
                    @for (p of r.problems; track $index) {
                      <tr><td>{{ p.lineNumber ?? '-' }}</td><td>{{ p.etsyOrderId ?? '-' }}</td><td>{{ p.message }}</td></tr>
                    }
                  </tbody>
                </table>
              </div>
            }
          </div>
        }

        <div class="card">
          <h2>Import history</h2>
          @if (history().length === 0) {
            <p class="muted">Nothing imported into this shop yet. Try a file from the project's <code>samples/</code> folder.</p>
          } @else {
            <div class="table-wrap">
              <table>
                <thead>
                  <tr><th>When</th><th>File</th><th class="num">Added</th><th class="num">Skipped</th><th class="num">Unmatched</th><th class="num">Problems</th></tr>
                </thead>
                <tbody>
                  @for (b of history(); track b.id) {
                    <tr>
                      <td>{{ b.importedAt | date: 'medium' }}</td>
                      <td>{{ b.fileName ?? b.source }}</td>
                      <td class="num">{{ b.ordersAdded }}</td>
                      <td class="num">{{ b.ordersSkippedAsDuplicates }}</td>
                      <td class="num">{{ b.unmatchedItems }}</td>
                      <td class="num">{{ b.problemCount }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .drop {
      border: 2px dashed var(--line);
      text-align: center;
    }
    .drop--over {
      border-color: var(--jade-600);
      background: var(--jade-50);
    }
    .drop input {
      max-width: 360px;
      margin: 0 auto;
    }
  `,
})
export class ImportPage {
  protected readonly shops = inject(ShopContext);
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastService);
  private readonly live = inject(LiveService);

  protected readonly busy = signal(false);
  protected readonly dragging = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly report = signal<ImportReport | null>(null);
  protected readonly history = signal<ImportBatch[]>([]);

  constructor() {
    effect(() => {
      const shop = this.shops.selected();
      if (shop) {
        untracked(() => {
          this.report.set(null);
          void this.loadHistory(shop.id);
        });
      }
    });
  }

  protected onDragOver(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(true);
  }

  protected onDrop(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(false);
    const file = event.dataTransfer?.files[0];
    if (file) void this.upload(file);
  }

  protected onPicked(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = ''; // so picking the same file again still triggers a change
    if (file) void this.upload(file);
  }

  private async upload(file: File): Promise<void> {
    const shop = this.shops.selected();
    if (!shop || this.busy()) return;

    const problem = checkFile(file);
    if (problem) {
      this.error.set(problem);
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    try {
      const report = await this.api.uploadOrders(shop.id, file);
      this.report.set(report);
      this.toasts.show(`Imported ${report.ordersAdded} new order(s); ${report.ordersSkippedAsDuplicates} already there.`);
      // When live updates are on, the alerts arrive through them (in every open tab), so don't show them twice.
      if (this.live.status() !== 'live') {
        for (const alert of report.newStockAlerts) this.toasts.show(describeAlert(alert), 'warning', 10_000);
      }
      await this.loadHistory(shop.id);
    } catch (error) {
      this.error.set(describeError(error));
    } finally {
      this.busy.set(false);
    }
  }

  private async loadHistory(shopId: number): Promise<void> {
    try {
      this.history.set(await this.api.importHistory(shopId));
    } catch (error) {
      this.error.set(describeError(error));
    }
  }
}

/** The same checks the API makes, done first so you get an instant answer. Returns a message, or null if fine. */
export function checkFile(file: Pick<File, 'name' | 'size'>): string | null {
  if (!file.name.toLowerCase().endsWith('.csv')) return 'Choose the .csv file Etsy gives you (not .xlsx or .numbers).';
  if (file.size === 0) return 'That file is empty.';
  if (file.size > MaxBytes) return 'The file is over 5 MB. Export a shorter date range from Etsy.';
  return null;
}
