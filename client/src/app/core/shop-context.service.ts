import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Shop } from './api.models';

const StorageKey = 'makerledger.selectedShopId';

/**
 * The shop switcher: your shops, and which one the pages are showing.
 * The choice is remembered in the browser (localStorage), so a refresh keeps the same shop.
 * Only an id is stored there, never anything private.
 */
@Injectable({ providedIn: 'root' })
export class ShopContext {
  private readonly http = inject(HttpClient);

  readonly shops = signal<Shop[]>([]);
  readonly loaded = signal(false);
  private readonly selectedId = signal<number | null>(readStoredId());

  /** The selected shop, or the first one if nothing (valid) was selected. Null when you have no shops. */
  readonly selected = computed<Shop | null>(() => {
    const shops = this.shops();
    return shops.find((s) => s.id === this.selectedId()) ?? shops[0] ?? null;
  });

  async refresh(): Promise<void> {
    this.shops.set(await firstValueFrom(this.http.get<Shop[]>('/api/shops')));
    this.loaded.set(true);
  }

  select(shopId: number): void {
    this.selectedId.set(shopId);
    localStorage.setItem(StorageKey, String(shopId));
  }

  /** On logout: the next person on this browser shouldn't see the last shop list. */
  clear(): void {
    this.shops.set([]);
    this.loaded.set(false);
  }
}

function readStoredId(): number | null {
  const value = Number(localStorage.getItem(StorageKey));
  return Number.isInteger(value) && value > 0 ? value : null;
}
