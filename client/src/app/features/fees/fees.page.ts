import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FeeRates, FeeSchedule, Product, ProfitBreakdown } from '../../core/api.models';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/errors';
import { formatCad, formatPercent, percentToRate, rateToPercent, todayIso } from '../../core/format';
import { ShopContext } from '../../core/shop-context.service';
import { ToastService } from '../../core/toast.service';
import { NoShop } from '../../shared/no-shop';

/** How each rate is shown: percent boxes for rates, money boxes for fixed amounts. */
interface RateField {
  key: keyof FeeRates;
  label: string;
  kind: 'percent' | 'money';
  hint: string;
}

export const RateFields: RateField[] = [
  { key: 'listingFeeUsd', label: 'Listing fee (USD per item sold)', kind: 'money', hint: 'Etsy charges US$0.20 each time a listing sells or renews.' },
  { key: 'transactionFeeRate', label: 'Transaction fee', kind: 'percent', hint: 'Of item price + shipping + gift wrap.' },
  { key: 'processingFeeRate', label: 'Payment processing', kind: 'percent', hint: 'Etsy Payments, of the order total including tax.' },
  { key: 'processingFeeFixedCad', label: 'Processing fixed fee (CAD per order)', kind: 'money', hint: 'The flat part of the payment fee.' },
  { key: 'regulatoryFeeRate', label: 'Regulatory operating fee', kind: 'percent', hint: 'Check your Etsy statement; 0 if you are not charged one.' },
  { key: 'offsiteAdsFeeRate', label: 'Offsite Ads fee', kind: 'percent', hint: 'Only on sales that came from an Etsy ad.' },
  { key: 'offsiteAdsFeeCapUsd', label: 'Offsite Ads cap (USD per order)', kind: 'money', hint: 'Etsy never charges more than this for one order.' },
  { key: 'currencyConversionFeeRate', label: 'Currency conversion', kind: 'percent', hint: 'When the shop sells in a currency other than CAD.' },
  { key: 'taxOnFeesRate', label: 'Tax on fees (GST/HST)', kind: 'percent', hint: '0 if you are GST-registered and claim it back.' },
];

/** The form keeps percents as people type them (6.5), and converts to rates (0.065) only when saving. */
type RatesForm = Record<keyof FeeRates, number>;

@Component({
  selector: 'app-fees-page',
  imports: [FormsModule, NoShop],
  templateUrl: './fees.page.html',
  styles: `
    .layout {
      display: grid;
      gap: 1.25rem;
      grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
      align-items: start;
    }
    @media (max-width: 900px) {
      .layout {
        grid-template-columns: 1fr;
      }
    }
    .rate-input {
      display: flex;
      align-items: center;
      gap: 0.35rem;
    }
    .breakdown td:first-child {
      width: 60%;
    }
    .total td {
      font-weight: 700;
      border-top: 2px solid var(--ink);
    }
  `,
})
export class FeesPage {
  protected readonly shops = inject(ShopContext);
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastService);

  protected readonly fields = RateFields;
  protected readonly schedules = signal<FeeSchedule[]>([]);
  protected readonly products = signal<Product[]>([]);
  protected readonly defaults = signal<FeeRates | null>(null);
  protected readonly editingId = signal<number | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly preview = signal<ProfitBreakdown | null>(null);
  protected readonly previewError = signal<string | null>(null);
  protected readonly cad = formatCad;
  protected readonly percent = formatPercent;
  protected readonly ratePercent = rateToPercent;

  protected form: { effectiveFrom: string; note: string; rates: RatesForm } = { effectiveFrom: todayIso(), note: '', rates: {} as RatesForm };
  protected calc = { productId: null as number | null, quantity: 1, unitPrice: 50, shippingCharged: 0, discountAmount: 0, salesTax: 0, shippingLabelCostCad: 0, isOffsiteAdsSale: false, orderDate: todayIso() };
  private loadToken = 0;

  constructor() {
    effect(() => {
      const shop = this.shops.selected();
      if (shop) {
        untracked(() => {
          this.editingId.set(null);
          this.preview.set(null);
          void this.load(shop.id);
        });
      }
    });
  }

  protected startNew(): void {
    // Start from the newest schedule (or Etsy's defaults), since a new schedule usually changes one or two rates.
    const base = this.schedules()[0]?.rates ?? this.defaults();
    if (!base) return;
    this.form = { effectiveFrom: todayIso(), note: '', rates: toForm(base) };
    this.editingId.set('new');
  }

  protected edit(schedule: FeeSchedule): void {
    this.form = { effectiveFrom: schedule.effectiveFrom, note: schedule.note ?? '', rates: toForm(schedule.rates) };
    this.editingId.set(schedule.id);
  }

  protected async save(): Promise<void> {
    const shop = this.shops.selected();
    const id = this.editingId();
    if (!shop || id === null) return;
    const body = { effectiveFrom: this.form.effectiveFrom, note: this.form.note.trim() || null, rates: fromForm(this.form.rates) };

    await this.run(async () => {
      if (id === 'new') await this.api.createFeeSchedule(shop.id, body);
      else await this.api.updateFeeSchedule(shop.id, id, body);
      this.toasts.show('Fee schedule saved. Reports use it for orders on or after ' + body.effectiveFrom + '.');
      this.editingId.set(null);
      await this.load(shop.id);
    });
  }

  protected async remove(schedule: FeeSchedule): Promise<void> {
    const shop = this.shops.selected();
    if (!shop || !confirm(`Delete the fee schedule starting ${schedule.effectiveFrom}?`)) return;
    await this.run(async () => {
      await this.api.deleteFeeSchedule(shop.id, schedule.id);
      this.toasts.show('Fee schedule deleted.');
      if (this.editingId() === schedule.id) this.editingId.set(null);
      await this.load(shop.id);
    });
  }

  protected async calculate(): Promise<void> {
    const shop = this.shops.selected();
    if (!shop) return;
    const c = this.calc;
    this.previewError.set(null);
    try {
      this.preview.set(
        await this.api.previewProfit(shop.id, {
          lines: [{ productId: c.productId === null ? null : Number(c.productId), quantity: Number(c.quantity), unitPrice: Number(c.unitPrice) }],
          currencyCode: shop.currencyCode,
          orderDate: c.orderDate || null,
          discountAmount: Number(c.discountAmount) || 0,
          shippingCharged: Number(c.shippingCharged) || 0,
          salesTax: Number(c.salesTax) || 0,
          isOffsiteAdsSale: c.isOffsiteAdsSale,
          shippingLabelCostCad: Number(c.shippingLabelCostCad) || 0,
        }),
      );
    } catch (error) {
      this.preview.set(null);
      this.previewError.set(describeError(error));
    }
  }

  private async load(shopId: number): Promise<void> {
    const token = ++this.loadToken;
    this.error.set(null);
    try {
      const [schedules, defaults, products] = await Promise.all([
        this.api.feeSchedules(shopId),
        this.defaults() ? Promise.resolve(this.defaults()!) : this.api.feeDefaults(),
        this.api.products(shopId),
      ]);
      if (token !== this.loadToken) return;
      this.schedules.set([...schedules].sort((a, b) => b.effectiveFrom.localeCompare(a.effectiveFrom)));
      this.defaults.set(defaults);
      this.products.set(products);
    } catch (error) {
      if (token === this.loadToken) this.error.set(describeError(error));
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

/** Rates (0.065) -> what the form shows (6.5 for percents; money unchanged). */
export function toForm(rates: FeeRates): RatesForm {
  const form = {} as RatesForm;
  for (const field of RateFields) {
    form[field.key] = field.kind === 'percent' ? rateToPercent(rates[field.key]) : rates[field.key];
  }
  return form;
}

/** What the form shows -> rates the API stores. */
export function fromForm(form: RatesForm): FeeRates {
  const rates = {} as FeeRates;
  for (const field of RateFields) {
    const value = Number(form[field.key]) || 0;
    rates[field.key] = field.kind === 'percent' ? percentToRate(value) : value;
  }
  return rates;
}
