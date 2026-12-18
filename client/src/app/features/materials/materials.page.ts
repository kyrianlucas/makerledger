import { DecimalPipe } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Material, StockMovement } from '../../core/api.models';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/errors';
import { LiveService, describeAlert } from '../../core/live.service';
import { formatCad, todayIso } from '../../core/format';
import { ShopContext } from '../../core/shop-context.service';
import { ToastService } from '../../core/toast.service';
import { NoShop } from '../../shared/no-shop';
import { StockHistory } from '../../shared/stock-history';
import { emptyToNull } from '../products/products.page';

interface MaterialDraft {
  name: string;
  unit: string;
  unitCostCad: number;
  stockQuantity: number;
  lowStockThreshold: number | null;
}

/** Supplies used to make products: beads, watch faces, clasps, boxes… */
@Component({
  selector: 'app-materials-page',
  imports: [FormsModule, DecimalPipe, NoShop, StockHistory],
  template: `
    <div class="page">
      @if (!shops.selected()) {
        <app-no-shop />
      } @else {
        <div class="page-header">
          <div>
            <h1>Materials</h1>
            <p class="muted">What {{ shops.selected()!.name }} makes things from. Costs are in CAD per unit.</p>
          </div>
          <button type="button" (click)="startNew()">+ New material</button>
        </div>

        @if (error()) {
          <div class="notice error" role="alert">{{ error() }}</div>
        }

        <div class="layout">
          <div class="card">
            @if (materials().length === 0) {
              <div class="empty">No materials yet. Digital-only shops don't need any.</div>
            } @else {
              <div class="table-wrap">
                <table>
                  <thead>
                    <tr><th>Name</th><th class="num">Cost / unit</th><th class="num">In stock</th><th class="num">Used by</th></tr>
                  </thead>
                  <tbody>
                    @for (m of materials(); track m.id) {
                      <tr [class.selected]="m.id === selectedId()" (click)="select(m)">
                        <td>{{ m.name }}</td>
                        <td class="num">{{ cad(m.unitCostCad) }} / {{ m.unit }}</td>
                        <td class="num">
                          {{ m.stockQuantity | number: '1.0-3' }} {{ m.unit }}
                          @if (m.isLowStock) {
                            <span class="badge" [class.low]="m.stockQuantity > 0" [class.out]="m.stockQuantity <= 0">
                              {{ m.stockQuantity > 0 ? 'Low' : 'Out' }}
                            </span>
                          }
                        </td>
                        <td class="num">{{ m.usedByProducts }} product(s)</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            }
          </div>

          @if (selectedId() !== null) {
            <div>
              <form class="card" (ngSubmit)="save()" #form="ngForm">
                <h2>{{ selectedId() === 'new' ? 'New material' : 'Edit material' }}</h2>
                <div class="field">
                  <label for="m-name">Name</label>
                  <input id="m-name" name="name" required maxlength="200" [(ngModel)]="draft.name" placeholder="Jade bead 8mm" />
                </div>
                <div class="grid">
                  <div class="field">
                    <label for="m-unit">Unit</label>
                    <input id="m-unit" name="unit" required maxlength="20" [(ngModel)]="draft.unit" placeholder="piece, gram, metre" />
                  </div>
                  <div class="field">
                    <label for="m-cost">Cost per unit (CAD)</label>
                    <input id="m-cost" name="unitCostCad" type="number" min="0" step="any" required [(ngModel)]="draft.unitCostCad" />
                  </div>
                  @if (selectedId() === 'new') {
                    <div class="field">
                      <label for="m-stock">In stock now</label>
                      <input id="m-stock" name="stockQuantity" type="number" min="0" step="any" required [(ngModel)]="draft.stockQuantity" />
                    </div>
                  }
                  <div class="field">
                    <label for="m-threshold">Warn at or below</label>
                    <input id="m-threshold" name="lowStockThreshold" type="number" min="0" step="any" [(ngModel)]="draft.lowStockThreshold" />
                  </div>
                </div>
                <div class="row">
                  <button type="submit" [disabled]="busy() || form.invalid">Save</button>
                  <button type="button" class="secondary" (click)="selectedId.set(null)">Close</button>
                  <span class="spacer"></span>
                  @if (selected(); as m) {
                    <button type="button" class="danger small" (click)="remove(m)" [disabled]="busy()">Delete</button>
                  }
                </div>
              </form>

              @if (selected(); as m) {
                <div class="card">
                  <h2>Stock</h2>
                  <p class="small muted">
                    {{ m.stockQuantity | number: '1.0-3' }} {{ m.unit }} in stock{{ m.stockCountedOn ? ', last counted ' + m.stockCountedOn : '' }}.
                  </p>
                  <div class="grid">
                    <div class="field">
                      <label for="ms-qty">Quantity ({{ m.unit }})</label>
                      <input id="ms-qty" type="number" min="0" step="any" [(ngModel)]="stock.quantity" />
                    </div>
                    <div class="field">
                      <label for="ms-date">Counted on</label>
                      <input id="ms-date" type="date" [(ngModel)]="stock.countedOn" />
                    </div>
                  </div>
                  <div class="field">
                    <label for="ms-note">Note (optional)</label>
                    <input id="ms-note" maxlength="500" [(ngModel)]="stock.note" placeholder="e.g. supplier order #" />
                  </div>
                  <div class="row">
                    <button type="button" (click)="adjust('Restock')" [disabled]="busy() || stock.quantity <= 0">I bought more</button>
                    <button type="button" class="secondary" (click)="adjust('Count')" [disabled]="busy()">Set count</button>
                  </div>
                </div>

                <div class="card">
                  <h2>Stock history</h2>
                  <app-stock-history [movements]="history()" />
                </div>
              }
            </div>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .layout {
      display: grid;
      gap: 1.25rem;
      grid-template-columns: minmax(0, 1.3fr) minmax(0, 1fr);
      align-items: start;
    }
    @media (max-width: 900px) {
      .layout {
        grid-template-columns: 1fr;
      }
    }
    tbody tr {
      cursor: pointer;
    }
  `,
})
export class MaterialsPage {
  protected readonly shops = inject(ShopContext);
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastService);
  private readonly live = inject(LiveService);

  protected readonly materials = signal<Material[]>([]);
  protected readonly history = signal<StockMovement[]>([]);
  protected readonly selectedId = signal<number | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly cad = formatCad;
  protected readonly selected = computed(() => {
    const id = this.selectedId();
    return typeof id === 'number' ? (this.materials().find((m) => m.id === id) ?? null) : null;
  });

  protected draft: MaterialDraft = emptyDraft();
  protected stock = { quantity: 1, countedOn: todayIso(), note: '' };
  private loadToken = 0;

  constructor() {
    effect(() => {
      const shop = this.shops.selected();
      if (shop) {
        untracked(() => {
          this.selectedId.set(null);
          void this.load(shop.id);
        });
      }
    });
  }

  protected startNew(): void {
    this.selectedId.set('new');
    this.draft = emptyDraft();
    this.error.set(null);
  }

  protected select(material: Material): void {
    this.selectedId.set(material.id);
    this.error.set(null);
    this.draft = { ...material };
    this.stock = { quantity: 1, countedOn: todayIso(), note: '' };
    void this.loadHistory(material.id);
  }

  protected async save(): Promise<void> {
    const shop = this.shops.selected();
    if (!shop) return;
    const d = this.draft;
    const common = { name: d.name.trim(), unit: d.unit.trim(), unitCostCad: Number(d.unitCostCad), lowStockThreshold: emptyToNull(d.lowStockThreshold) };

    await this.run(async () => {
      const id = this.selectedId();
      const saved =
        id === 'new'
          ? await this.api.createMaterial(shop.id, { ...common, stockQuantity: Number(d.stockQuantity) || 0 })
          : await this.api.updateMaterial(shop.id, id as number, common);
      this.toasts.show(`Saved "${saved.name}".`);
      await this.load(shop.id);
      this.select(saved);
    });
  }

  protected async remove(material: Material): Promise<void> {
    const shop = this.shops.selected();
    if (!shop || !confirm(`Delete "${material.name}"? Its stock history is deleted too.`)) return;
    await this.run(async () => {
      await this.api.deleteMaterial(shop.id, material.id);
      this.toasts.show(`Deleted "${material.name}".`);
      this.selectedId.set(null);
      await this.load(shop.id);
    });
  }

  protected async adjust(kind: 'Restock' | 'Count'): Promise<void> {
    const shop = this.shops.selected();
    const material = this.selected();
    if (!shop || !material) return;

    await this.run(async () => {
      const result = await this.api.adjustMaterialStock(shop.id, material.id, {
        kind,
        quantity: Number(this.stock.quantity),
        countedOn: kind === 'Count' ? this.stock.countedOn || null : null,
        note: this.stock.note.trim() || null,
      });
      this.toasts.show(`${material.name}: ${result.item.stockQuantity} ${material.unit} in stock.`);
      // Live updates already show these (in every tab); only show them here when live updates are off.
      if (this.live.status() !== 'live') {
        for (const a of result.newAlerts) this.toasts.show(describeAlert(a), 'warning', 10_000);
      }
      await this.load(shop.id);
      this.select(result.item);
    });
  }

  private async load(shopId: number): Promise<void> {
    const token = ++this.loadToken;
    try {
      const materials = await this.api.materials(shopId);
      if (token === this.loadToken) this.materials.set(materials);
    } catch (error) {
      if (token === this.loadToken) this.error.set(describeError(error));
    }
  }

  private async loadHistory(materialId: number): Promise<void> {
    const shop = this.shops.selected();
    if (!shop) return;
    try {
      this.history.set(await this.api.stockMovements(shop.id, { materialId, take: 10 }));
    } catch {
      this.history.set([]);
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (error) {
      this.error.set(describeError(error));
    } finally {
      this.busy.set(false);
    }
  }
}

function emptyDraft(): MaterialDraft {
  return { name: '', unit: 'piece', unitCostCad: 0, stockQuantity: 0, lowStockThreshold: null };
}
