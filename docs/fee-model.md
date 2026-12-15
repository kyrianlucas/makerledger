# How MakerLedger calculates profit

All profit is reported in **CAD**, the currency of the seller's Etsy payment account.

## The formula

```
Sale amount  = item prices - discounts + shipping the buyer paid     (order currency)
Revenue      = Sale amount converted to CAD                           (sales tax is NOT revenue)
Profit       = Revenue - Etsy fees - materials - postage
Margin       = Profit / Revenue
```

Each fee is worked out in the order's currency, converted to CAD, then rounded to the cent (half-cents round up).

## Fees

| Fee | Default (Dec 2026) | Charged on |
|---|---|---|
| Listing / auto-renew | 0.20 USD per unit sold | Each unit sold renews the listing |
| Transaction | 6.5% | Sale amount (items after discounts + shipping) |
| Payment processing | 3% + CA$0.25 | Buyer's **full** total, including sales tax |
| Regulatory operating fee | 0.5% | Sale amount |
| Offsite Ads (ad sales only) | 15%, capped at 100 USD per order | Sale amount |
| Currency conversion (non-CAD orders) | 2.5% | Sale amount |
| Tax on fees (optional) | 0% | Total of the fees above (e.g. 5% GST if you don't claim it back) |

The defaults are in `src/MakerLedger.Api/appsettings.json` (`EtsyFeeDefaults`). Each shop can add **dated fee schedules** through `/api/shops/{id}/fee-schedules`. When Etsy changes a fee, you add a schedule starting on the change date. Older orders keep the rates that applied when they were sold.

## Known simplifications and things to verify

- **Regulatory operating fee for Canada:** sources disagree (0.5% vs 1.15%). The default is 0.5%. **Check your own Etsy monthly statement** and set the right value in a fee schedule.
- **Offsite Ads rate** is 15% for shops under US$10,000/year in sales and 12% above. Set it per shop.
- **International buyers** can carry a higher processing rate (4% + CA$0.25). The model uses one processing rate per shop.
- The **listing fee** model charges one renewal per unit sold. It doesn't count the original fee you paid when you first created the listing, or renewals of listings that never sold.
- **Exchange rates** are the Bank of Canada's daily rate for the order date (the latest business day on or before it). Etsy's own conversion rate can differ slightly.

## Sources (researched December 2026)

Etsy's own fee pages block automated readers, so the defaults come from recent seller guides that agree with each other, plus Etsy's help-centre statements:

- [Etsy fees and taxes help article](https://help.etsy.com/hc/en-us/articles/115014483627-)
- [makerfees.com: Etsy fees in Canada 2026](https://makerfees.com/etsy-fees-canada/)
- [sellerfeetools.com: Etsy fees explained 2026](https://sellerfeetools.com/guides/etsy-fees-explained)
- [listadum.com: Etsy fees Canada 2026](https://www.listadum.com/etsy-fee-calculator/canada)
- [feeproofed.com: Etsy fees Canada and Australia 2026](https://www.feeproofed.com/guides/etsy-fees-canada-australia-2026/)
- [Printful: how much does Etsy take per sale](https://www.printful.com/ca/blog/how-much-does-etsy-take-per-sale)
- [Bank of Canada Valet API](https://www.bankofcanada.ca/valet/docs)
