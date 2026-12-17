# Sample data

Everything here is **made up**: shops, products, order numbers, buyer usernames and addresses. You can try MakerLedger without an Etsy account.

| File | What it is |
|---|---|
| `demo-jade-and-hour_order-items_2026.csv` | 48 orders (55 item rows) of jade watches in **CAD**, Jul to Dec 2026. Includes coupons, multi-item orders, Canadian sales tax and one product (`JBW-ROSE`) that isn't in the app yet |
| `demo-pixel-meadow-prints_order-items_2026.csv` | 96 orders (102 rows) of digital prints in **USD**, so currency conversion kicks in. Includes one unmatched product (`DP-CUSTOM`) |
| `messy-example_order-items.csv` | A deliberately broken file: shuffled, oddly-cased headers, `$1,049.00` prices, a duplicate row, an impossible date, a bad quantity, a missing order id, mixed currencies, and a multi-line item name |
| `generate-samples.ps1` | Re-creates the two demo files (fixed random seed, so you get the same output every time) |

## Using your own Etsy data

In Etsy: **Shop Manager → Settings → Options → Download Data → Orders → "Order Items"**, then choose a month or year. Upload that file in MakerLedger.

Keep your real exports in a `private-data/` folder. It's git-ignored, so they're never committed.
