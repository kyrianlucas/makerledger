import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import {
  CreateMaterialRequest,
  CreateProductRequest,
  FeeRates,
  FeeSchedule,
  ImportBatch,
  ImportReport,
  Material,
  Product,
  ProfitBreakdown,
  ProductMarginReport,
  ProfitPreviewRequest,
  ReportGrouping,
  SaveFeeScheduleRequest,
  SaveShopRequest,
  Shop,
  StockAdjustmentRequest,
  StockAlert,
  StockChangeResult,
  StockMovement,
  SummaryReport,
  TimeSeriesReport,
  UpdateMaterialRequest,
  UpdateProductRequest,
} from './api.models';

/**
 * Every call the app makes to the MakerLedger API, in one place.
 * Each method returns a Promise, so pages can simply `await` it.
 * Paths are relative ("/api/..."): in development the Angular dev server forwards them to the API (proxy.conf.json).
 */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // ---------- Shops ----------
  createShop = (body: SaveShopRequest) => this.send(this.http.post<Shop>('/api/shops', body));
  updateShop = (id: number, body: SaveShopRequest) => this.send(this.http.put<Shop>(`/api/shops/${id}`, body));
  deleteShop = (id: number) => this.send(this.http.delete<void>(`/api/shops/${id}`));

  // ---------- Imports ----------
  uploadOrders(shopId: number, file: File): Promise<ImportReport> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.send(this.http.post<ImportReport>(`/api/shops/${shopId}/imports`, form));
  }

  importHistory = (shopId: number) => this.send(this.http.get<ImportBatch[]>(`/api/shops/${shopId}/imports`));

  // ---------- Products ----------
  products = (shopId: number, includeArchived = false) =>
    this.send(this.http.get<Product[]>(`/api/shops/${shopId}/products`, { params: { includeArchived } }));
  createProduct = (shopId: number, body: CreateProductRequest) =>
    this.send(this.http.post<Product>(`/api/shops/${shopId}/products`, body));
  updateProduct = (shopId: number, id: number, body: UpdateProductRequest) =>
    this.send(this.http.put<Product>(`/api/shops/${shopId}/products/${id}`, body));
  deleteProduct = (shopId: number, id: number) => this.send(this.http.delete<void>(`/api/shops/${shopId}/products/${id}`));
  adjustProductStock = (shopId: number, id: number, body: StockAdjustmentRequest) =>
    this.send(this.http.post<StockChangeResult<Product>>(`/api/shops/${shopId}/products/${id}/stock`, body));
  recordProduction = (shopId: number, id: number, quantity: number, note: string | null) =>
    this.send(this.http.post<StockChangeResult<Product>>(`/api/shops/${shopId}/products/${id}/production`, { quantity, note }));

  // ---------- Materials ----------
  materials = (shopId: number) => this.send(this.http.get<Material[]>(`/api/shops/${shopId}/materials`));
  createMaterial = (shopId: number, body: CreateMaterialRequest) =>
    this.send(this.http.post<Material>(`/api/shops/${shopId}/materials`, body));
  updateMaterial = (shopId: number, id: number, body: UpdateMaterialRequest) =>
    this.send(this.http.put<Material>(`/api/shops/${shopId}/materials/${id}`, body));
  deleteMaterial = (shopId: number, id: number) => this.send(this.http.delete<void>(`/api/shops/${shopId}/materials/${id}`));
  adjustMaterialStock = (shopId: number, id: number, body: StockAdjustmentRequest) =>
    this.send(this.http.post<StockChangeResult<Material>>(`/api/shops/${shopId}/materials/${id}/stock`, body));

  // ---------- Stock ----------
  stockAlerts = (shopId: number) => this.send(this.http.get<StockAlert[]>(`/api/shops/${shopId}/stock/alerts`));
  stockMovements(shopId: number, filter: { productId?: number; materialId?: number; take?: number } = {}): Promise<StockMovement[]> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(filter)) {
      if (value !== undefined) params = params.set(key, value);
    }
    return this.send(this.http.get<StockMovement[]>(`/api/shops/${shopId}/stock/movements`, { params }));
  }

  // ---------- Fees ----------
  feeDefaults = () => this.send(this.http.get<FeeRates>('/api/fee-defaults'));
  feeSchedules = (shopId: number) => this.send(this.http.get<FeeSchedule[]>(`/api/shops/${shopId}/fee-schedules`));
  createFeeSchedule = (shopId: number, body: SaveFeeScheduleRequest) =>
    this.send(this.http.post<FeeSchedule>(`/api/shops/${shopId}/fee-schedules`, body));
  updateFeeSchedule = (shopId: number, id: number, body: SaveFeeScheduleRequest) =>
    this.send(this.http.put<FeeSchedule>(`/api/shops/${shopId}/fee-schedules/${id}`, body));
  deleteFeeSchedule = (shopId: number, id: number) =>
    this.send(this.http.delete<void>(`/api/shops/${shopId}/fee-schedules/${id}`));
  previewProfit = (shopId: number, body: ProfitPreviewRequest) =>
    this.send(this.http.post<ProfitBreakdown>(`/api/shops/${shopId}/profit/preview`, body));

  // ---------- Reports ----------
  summary = (range: ReportRange) => this.send(this.http.get<SummaryReport>('/api/reports/summary', { params: rangeParams(range) }));

  profitOverTime = (range: ReportRange, groupBy: ReportGrouping) =>
    this.send(this.http.get<TimeSeriesReport>('/api/reports/profit-over-time', { params: rangeParams(range).set('groupBy', groupBy) }));

  productMargins = (range: ReportRange) =>
    this.send(this.http.get<ProductMarginReport>('/api/reports/products', { params: rangeParams(range) }));

  private send<T>(request: Observable<T>): Promise<T> {
    return firstValueFrom(request);
  }
}

/** Which shop (null = all my shops) and which dates (yyyy-MM-dd; left out = the API's default, the last 12 months). */
export interface ReportRange {
  shopId: number | null;
  from?: string;
  to?: string;
}

function rangeParams({ shopId, from, to }: ReportRange): HttpParams {
  let params = new HttpParams();
  if (shopId !== null) params = params.set('shopId', shopId);
  if (from) params = params.set('from', from);
  if (to) params = params.set('to', to);
  return params;
}
