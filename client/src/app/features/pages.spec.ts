import { FeeRates } from '../core/api.models';
import { safeReturnUrl } from './auth/login.page';
import { fromForm, toForm } from './fees/fees.page';
import { checkFile } from './import/import.page';
import { emptyToNull } from './products/products.page';

describe('safeReturnUrl', () => {
  it('allows links inside the app', () => {
    expect(safeReturnUrl('/products')).toBe('/products');
    expect(safeReturnUrl('/import?x=1')).toBe('/import?x=1');
  });

  it('refuses links to other sites (open-redirect protection)', () => {
    expect(safeReturnUrl('https://evil.example')).toBe('/');
    expect(safeReturnUrl('//evil.example')).toBe('/');
    expect(safeReturnUrl('')).toBe('/');
    expect(safeReturnUrl(null)).toBe('/');
  });
});

describe('checkFile', () => {
  it('accepts a CSV', () => {
    expect(checkFile({ name: 'EtsySoldOrderItems2026.CSV', size: 1000 })).toBeNull();
  });

  it('rejects other file types, empty files and files over 5 MB', () => {
    expect(checkFile({ name: 'orders.xlsx', size: 1000 })).toContain('.csv');
    expect(checkFile({ name: 'orders.csv', size: 0 })).toContain('empty');
    expect(checkFile({ name: 'orders.csv', size: 6 * 1024 * 1024 })).toContain('5 MB');
  });
});

describe('fee form conversion', () => {
  const rates: FeeRates = {
    listingFeeUsd: 0.2,
    transactionFeeRate: 0.065,
    processingFeeRate: 0.03,
    processingFeeFixedCad: 0.25,
    regulatoryFeeRate: 0.0115,
    offsiteAdsFeeRate: 0.15,
    offsiteAdsFeeCapUsd: 100,
    currencyConversionFeeRate: 0.025,
    taxOnFeesRate: 0.13,
  };

  it('shows rates as percents but leaves money amounts alone', () => {
    const form = toForm(rates);
    expect(form.transactionFeeRate).toBe(6.5);
    expect(form.taxOnFeesRate).toBe(13);
    expect(form.listingFeeUsd).toBe(0.2);
    expect(form.offsiteAdsFeeCapUsd).toBe(100);
  });

  it('round-trips exactly', () => {
    expect(fromForm(toForm(rates))).toEqual(rates);
  });

  it('treats an empty box as 0', () => {
    const form = { ...toForm(rates), regulatoryFeeRate: '' as unknown as number };
    expect(fromForm(form).regulatoryFeeRate).toBe(0);
  });
});

describe('emptyToNull', () => {
  it('turns a cleared number box into null but keeps 0', () => {
    expect(emptyToNull('')).toBeNull();
    expect(emptyToNull(null)).toBeNull();
    expect(emptyToNull(undefined)).toBeNull();
    expect(emptyToNull(0)).toBe(0);
    expect(emptyToNull('4')).toBe(4);
  });
});
