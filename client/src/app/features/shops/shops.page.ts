import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SaveShopRequest, Shop } from '../../core/api.models';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/errors';
import { ShopContext } from '../../core/shop-context.service';
import { ToastService } from '../../core/toast.service';

/** Add, rename and delete shops. Each Etsy shop is kept separate; reports can still combine them (all in CAD). */
@Component({
  selector: 'app-shops-page',
  imports: [FormsModule, DatePipe],
  template: `
    <div class="page">
      <div class="page-header">
        <div>
          <h1>Shops</h1>
          <p class="muted">One per Etsy shop. The currency is the one your Etsy shop sells in; profit is always shown in CAD.</p>
        </div>
      </div>

      @if (error()) {
        <div class="notice error" role="alert">{{ error() }}</div>
      }

      <form class="card" (ngSubmit)="save()" #form="ngForm">
        <h2>{{ editingId() ? 'Edit shop' : 'Add a shop' }}</h2>
        <div class="grid">
          <div class="field">
            <label for="shop-name">Name</label>
            <input id="shop-name" name="name" required maxlength="100" [(ngModel)]="draft.name" placeholder="Jade & Hour" />
          </div>
          <div class="field">
            <label for="shop-currency">Currency</label>
            <select id="shop-currency" name="currencyCode" [(ngModel)]="draft.currencyCode">
              @for (code of currencies; track code) {
                <option [value]="code">{{ code }}</option>
              }
            </select>
          </div>
          <div class="field">
            <label for="shop-etsy">Etsy shop ID (optional)</label>
            <input id="shop-etsy" name="etsyShopId" type="number" min="1" [(ngModel)]="draft.etsyShopId" />
            <div class="hint">Only needed later, for the Etsy API connection.</div>
          </div>
        </div>
        <div class="row">
          <button type="submit" [disabled]="busy() || form.invalid">{{ editingId() ? 'Save changes' : 'Add shop' }}</button>
          @if (editingId()) {
            <button type="button" class="secondary" (click)="resetForm()">Cancel</button>
          }
        </div>
      </form>

      <div class="card">
        @if (shops.shops().length === 0) {
          <div class="empty">No shops yet. Add your first one above.</div>
        } @else {
          <div class="table-wrap">
            <table>
              <thead>
                <tr><th>Name</th><th>Currency</th><th class="num">Products</th><th>Added</th><th></th></tr>
              </thead>
              <tbody>
                @for (shop of shops.shops(); track shop.id) {
                  <tr [class.selected]="shop.id === shops.selected()?.id">
                    <td>{{ shop.name }}</td>
                    <td>{{ shop.currencyCode }}</td>
                    <td class="num">{{ shop.productCount }}</td>
                    <td>{{ shop.createdAt | date: 'mediumDate' }}</td>
                    <td class="num">
                      <button type="button" class="link small" (click)="edit(shop)">Edit</button>
                      <button type="button" class="link small" (click)="remove(shop)">Delete</button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </div>
    </div>
  `,
})
export class ShopsPage {
  protected readonly shops = inject(ShopContext);
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastService);

  protected readonly currencies = ['CAD', 'USD', 'EUR', 'GBP', 'AUD'];
  protected readonly editingId = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected draft: SaveShopRequest = emptyDraft();

  protected edit(shop: Shop): void {
    this.editingId.set(shop.id);
    this.draft = { name: shop.name, currencyCode: shop.currencyCode, etsyShopId: shop.etsyShopId };
  }

  protected resetForm(): void {
    this.editingId.set(null);
    this.draft = emptyDraft();
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const body = { ...this.draft, name: this.draft.name.trim(), etsyShopId: this.draft.etsyShopId || null };
      const id = this.editingId();
      const saved = id ? await this.api.updateShop(id, body) : await this.api.createShop(body);
      await this.shops.refresh();
      if (!id) this.shops.select(saved.id);
      this.toasts.show(id ? 'Shop saved.' : `Added "${saved.name}".`);
      this.resetForm();
    } catch (error) {
      this.error.set(describeError(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(shop: Shop): Promise<void> {
    const sure = confirm(
      `Delete "${shop.name}"?\n\nThis permanently deletes its products, materials, orders, imports and stock history. It can't be undone.`,
    );
    if (!sure) return;

    this.error.set(null);
    try {
      await this.api.deleteShop(shop.id);
      await this.shops.refresh();
      this.toasts.show(`Deleted "${shop.name}".`);
      if (this.editingId() === shop.id) this.resetForm();
    } catch (error) {
      this.error.set(describeError(error));
    }
  }
}

function emptyDraft(): SaveShopRequest {
  return { name: '', currencyCode: 'CAD', etsyShopId: null };
}
