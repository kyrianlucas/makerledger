import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Material, Product, ProductKind, RecipeLine, StockAlert, StockMovement } from '../../core/api.models';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/errors';
import { LiveService, describeAlert } from '../../core/live.service';
import { formatCad, todayIso } from '../../core/format';
import { ShopContext } from '../../core/shop-context.service';
import { ToastService } from '../../core/toast.service';
import { NoShop } from '../../shared/no-shop';
import { StockHistory } from '../../shared/stock-history';

interface ProductDraft {
  name: string;
  sku: string;
  etsyListingId: number | null;
  kind: ProductKind;
  stockQuantity: number | null;
  lowStockThreshold: number | null;
  isActive: boolean;
  materials: RecipeLine[];
}

/** Products, their recipes (bill of materials) and their stock. */
@Component({
  selector: 'app-products-page',
  imports: [FormsModule, NoShop, StockHistory],
  templateUrl: './products.page.html',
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
    .recipe-line {
      display: grid;
      grid-template-columns: 1fr 110px auto;
      gap: 0.5rem;
      margin-bottom: 0.5rem;
    }
  `,
})
export class ProductsPage {
  protected readonly shops = inject(ShopContext);
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastService);
  private readonly live = inject(LiveService);

  protected readonly products = signal<Product[]>([]);
  protected readonly materials = signal<Material[]>([]);
  protected readonly history = signal<StockMovement[]>([]);
  protected readonly showArchived = signal(false);
  protected readonly selectedId = signal<number | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly cad = formatCad;

  protected readonly selected = computed(() => {
    const id = this.selectedId();
    return typeof id === 'number' ? (this.products().find((p) => p.id === id) ?? null) : null;
  });

  protected draft: ProductDraft = emptyDraft();
  protected stock = { quantity: 1, countedOn: todayIso(), note: '' };
  private loadToken = 0;

  constructor() {
    effect(() => {
      const shop = this.shops.selected();
      const archived = this.showArchived();
      if (shop) {
        untracked(() => {
          this.selectedId.set(null);
          void this.load(shop.id, archived);
        });
      }
    });
  }

  protected startNew(): void {
    this.selectedId.set('new');
    this.draft = emptyDraft();
    this.history.set([]);
    this.error.set(null);
  }

  protected select(product: Product): void {
    this.selectedId.set(product.id);
    this.error.set(null);
    this.draft = {
      name: product.name,
      sku: product.sku ?? '',
      etsyListingId: product.etsyListingId,
      kind: product.kind,
      stockQuantity: product.stockQuantity,
      lowStockThreshold: product.lowStockThreshold,
      isActive: product.isActive,
      materials: product.materials.map((m) => ({ materialId: m.materialId, quantityPerUnit: m.quantityPerUnit })),
    };
    this.stock = { quantity: 1, countedOn: todayIso(), note: '' };
    void this.loadHistory(product.id);
  }

  protected addRecipeLine(): void {
    const unused = this.materials().find((m) => !this.draft.materials.some((l) => l.materialId === m.id));
    if (unused) this.draft.materials = [...this.draft.materials, { materialId: unused.id, quantityPerUnit: 1 }];
  }

  protected removeRecipeLine(index: number): void {
    this.draft.materials = this.draft.materials.filter((_, i) => i !== index);
  }

  /** What the recipe costs per unit, worked out as you type (the API does the same sum). */
  protected recipeCost(): number {
    return this.draft.materials.reduce((sum, line) => {
      const material = this.materials().find((m) => m.id === Number(line.materialId));
      return sum + (material ? material.unitCostCad * (line.quantityPerUnit || 0) : 0);
    }, 0);
  }

  protected async save(): Promise<void> {
    const shop = this.shops.selected();
    if (!shop) return;
    const d = this.draft;
    const materials = d.kind === 'Digital' ? [] : d.materials.map((l) => ({ materialId: Number(l.materialId), quantityPerUnit: Number(l.quantityPerUnit) }));
    const common = {
      name: d.name.trim(),
      sku: d.sku.trim() || null,
      etsyListingId: d.etsyListingId || null,
      lowStockThreshold: d.kind === 'Digital' ? null : emptyToNull(d.lowStockThreshold),
      materials,
    };

    await this.run(async () => {
      const id = this.selectedId();
      const saved =
        id === 'new'
          ? await this.api.createProduct(shop.id, {
              ...common,
              kind: d.kind,
              stockQuantity: d.kind === 'Digital' ? null : emptyToNull(d.stockQuantity),
            })
          : await this.api.updateProduct(shop.id, id as number, { ...common, isActive: d.isActive });
      this.toasts.show(`Saved "${saved.name}".`);
      await this.load(shop.id, this.showArchived());
      this.select(saved);
    });
  }

  protected async remove(product: Product): Promise<void> {
    const shop = this.shops.selected();
    if (!shop || !confirm(`Delete "${product.name}"? Its stock history is deleted too.`)) return;
    await this.run(async () => {
      await this.api.deleteProduct(shop.id, product.id);
      this.toasts.show(`Deleted "${product.name}".`);
      this.selectedId.set(null);
      await this.load(shop.id, this.showArchived());
    });
  }

  protected async adjust(kind: 'Count' | 'Restock' | 'Make'): Promise<void> {
    const shop = this.shops.selected();
    const product = this.selected();
    if (!shop || !product) return;
    const quantity = Number(this.stock.quantity);
    const note = this.stock.note.trim() || null;

    await this.run(async () => {
      const result =
        kind === 'Make'
          ? await this.api.recordProduction(shop.id, product.id, quantity, note)
          : await this.api.adjustProductStock(shop.id, product.id, {
              kind,
              quantity,
              countedOn: kind === 'Count' ? this.stock.countedOn || null : null,
              note,
            });
      this.toasts.show(`${product.name}: stock is now ${result.item.stockQuantity}.`);
      this.announce(result.newAlerts);
      await this.load(shop.id, this.showArchived());
      this.select(result.item);
    });
  }

  /** Live updates already show these (in every tab); only show them here when live updates are off. */
  private announce(alerts: StockAlert[]): void {
    if (this.live.status() === 'live') return;
    for (const a of alerts) this.toasts.show(describeAlert(a), 'warning', 10_000);
  }

  private async load(shopId: number, includeArchived: boolean): Promise<void> {
    const token = ++this.loadToken;
    try {
      const [products, materials] = await Promise.all([this.api.products(shopId, includeArchived), this.api.materials(shopId)]);
      if (token !== this.loadToken) return;
      this.products.set(products);
      this.materials.set(materials);
    } catch (error) {
      if (token === this.loadToken) this.error.set(describeError(error));
    }
  }

  private async loadHistory(productId: number): Promise<void> {
    const shop = this.shops.selected();
    if (!shop) return;
    try {
      this.history.set(await this.api.stockMovements(shop.id, { productId, take: 10 }));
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

function emptyDraft(): ProductDraft {
  return { name: '', sku: '', etsyListingId: null, kind: 'Physical', stockQuantity: null, lowStockThreshold: null, isActive: true, materials: [] };
}

/** Number inputs give '' or null when cleared; the API wants null for "not set". */
export function emptyToNull(value: number | string | null | undefined): number | null {
  return value === null || value === undefined || value === '' ? null : Number(value);
}
