// The JSON shapes the MakerLedger API sends and receives (mirrors the C# "contracts").
// Dates are "yyyy-MM-dd" strings; money is a plain number in the stated currency (CAD unless said otherwise).

// ---------- Shops ----------
export interface Shop {
  id: number;
  name: string;
  currencyCode: string;
  etsyShopId: number | null;
  createdAt: string;
  productCount: number;
}

export interface SaveShopRequest {
  name: string;
  currencyCode: string;
  etsyShopId: number | null;
}

// ---------- Importing ----------
export interface ImportProblem {
  lineNumber: number | null;
  etsyOrderId: string | null;
  message: string;
}

export interface UnmatchedItem {
  sku: string | null;
  itemName: string;
  count: number;
}

export type StockItemType = 'Product' | 'Material';
export type StockAlertLevel = 'Low' | 'Out';

export interface StockAlert {
  itemType: StockItemType;
  itemId: number;
  name: string;
  quantity: number;
  threshold: number;
  unit: string;
  level: StockAlertLevel;
}

export interface ImportReport {
  importBatchId: number;
  source: string;
  fileName: string | null;
  sameFileAlreadyImportedAt: string | null;
  rowsRead: number;
  ordersAdded: number;
  ordersSkippedAsDuplicates: number;
  itemsAdded: number;
  unmatchedItems: UnmatchedItem[];
  problems: ImportProblem[];
  newStockAlerts: StockAlert[];
}

export interface ImportBatch {
  id: number;
  source: string;
  fileName: string | null;
  importedAt: string;
  rowsRead: number;
  ordersAdded: number;
  ordersSkippedAsDuplicates: number;
  itemsAdded: number;
  unmatchedItems: number;
  problemCount: number;
}

// ---------- Inventory ----------
export type ProductKind = 'Physical' | 'Digital';
export type StockMode = 'MadeAhead' | 'MadeToOrder' | 'Digital';

export interface RecipeLine {
  materialId: number;
  quantityPerUnit: number;
}

export interface RecipeLineView extends RecipeLine {
  name: string;
  unit: string;
  unitCostCad: number;
}

export interface Product {
  id: number;
  name: string;
  sku: string | null;
  etsyListingId: number | null;
  kind: ProductKind;
  stockMode: StockMode;
  stockQuantity: number | null;
  lowStockThreshold: number | null;
  stockCountedOn: string | null;
  isActive: boolean;
  isLowStock: boolean;
  materialCostPerUnitCad: number;
  materials: RecipeLineView[];
}

export interface CreateProductRequest {
  name: string;
  sku: string | null;
  etsyListingId: number | null;
  kind: ProductKind;
  stockQuantity: number | null;
  lowStockThreshold: number | null;
  materials: RecipeLine[];
}

export interface UpdateProductRequest {
  name: string;
  sku: string | null;
  etsyListingId: number | null;
  lowStockThreshold: number | null;
  isActive: boolean;
  materials: RecipeLine[];
}

export interface Material {
  id: number;
  name: string;
  unit: string;
  unitCostCad: number;
  stockQuantity: number;
  lowStockThreshold: number | null;
  stockCountedOn: string | null;
  isLowStock: boolean;
  usedByProducts: number;
}

export interface CreateMaterialRequest {
  name: string;
  unit: string;
  unitCostCad: number;
  stockQuantity: number;
  lowStockThreshold: number | null;
}

export interface UpdateMaterialRequest {
  name: string;
  unit: string;
  unitCostCad: number;
  lowStockThreshold: number | null;
}

export type StockAdjustmentKind = 'Restock' | 'Count';

export interface StockAdjustmentRequest {
  kind: StockAdjustmentKind;
  quantity: number;
  countedOn: string | null;
  note: string | null;
}

export interface StockChangeResult<T> {
  item: T;
  newAlerts: StockAlert[];
}

export type StockMovementReason = 'Sale' | 'Production' | 'Restock' | 'Count';

export interface StockMovement {
  id: number;
  createdAt: string;
  reason: StockMovementReason;
  itemType: StockItemType;
  itemId: number;
  itemName: string;
  change: number;
  quantityAfter: number;
  etsyOrderId: string | null;
  note: string | null;
}

// ---------- Fees ----------
export interface FeeRates {
  listingFeeUsd: number;
  transactionFeeRate: number;
  processingFeeRate: number;
  processingFeeFixedCad: number;
  regulatoryFeeRate: number;
  offsiteAdsFeeRate: number;
  offsiteAdsFeeCapUsd: number;
  currencyConversionFeeRate: number;
  taxOnFeesRate: number;
}

export interface FeeSchedule {
  id: number;
  effectiveFrom: string;
  rates: FeeRates;
  note: string | null;
}

export interface SaveFeeScheduleRequest {
  effectiveFrom: string;
  rates: FeeRates;
  note: string | null;
}

export type FeeType = 'Listing' | 'Transaction' | 'Processing' | 'Regulatory' | 'OffsiteAds' | 'CurrencyConversion' | 'TaxOnFees';

export interface FeeLine {
  type: FeeType;
  amountCad: number;
  explanation: string;
}

export interface ProfitBreakdown {
  revenueCad: number;
  fees: FeeLine[];
  totalFeesCad: number;
  materialCostCad: number;
  shippingLabelCostCad: number;
  profitCad: number;
  marginPercent: number | null;
  rateToCad: number;
}

export interface ProfitPreviewRequest {
  lines: { productId: number | null; quantity: number; unitPrice: number }[];
  currencyCode: string | null;
  orderDate: string | null;
  discountAmount: number;
  shippingCharged: number;
  salesTax: number;
  isOffsiteAdsSale: boolean;
  shippingLabelCostCad: number;
}

// ---------- Reports ----------
export interface ProfitTotals {
  orders: number;
  unitsSold: number;
  revenueCad: number;
  feesCad: number;
  materialsCad: number;
  postageCad: number;
  profitCad: number;
  marginPercent: number | null;
}

export interface ReportScope {
  shopIds: number[];
  from: string;
  to: string;
  ordersMissingExchangeRate: number;
  warnings: string[];
}

export interface SummaryReport {
  scope: ReportScope;
  totals: ProfitTotals;
  feesByType: Partial<Record<FeeType, number>>;
}

export type ReportGrouping = 'Day' | 'Week' | 'Month';

export interface TimePoint {
  periodStart: string;
  totals: ProfitTotals;
}

export interface TimeSeriesReport {
  scope: ReportScope;
  groupBy: ReportGrouping;
  points: TimePoint[];
}

export interface ProductMargin {
  productId: number | null;
  shopId: number | null;
  name: string;
  sku: string | null;
  totals: ProfitTotals;
}

export interface ProductMarginReport {
  scope: ReportScope;
  products: ProductMargin[];
  best: ProductMargin[];
  worst: ProductMargin[];
}

// ---------- Errors ----------
/** ASP.NET Core "problem details": the shape of every 4xx error. */
export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}
