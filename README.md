# MakerLedger

Profit and inventory dashboard for Etsy sellers: import orders, see your *true* profit after every Etsy fee, and track stock and materials.

> 🚧 Work in progress, built phase by phase. The full README (features, architecture diagram, screenshots) comes in the final phase.

## Tech stack

ASP.NET Core Web API (.NET 10) · Entity Framework Core · SQL Server (Docker) · SignalR · Angular · xUnit · GitHub Actions

## Project layout

```
src/MakerLedger.Core            Business logic (entities, fee engine). No database code.
src/MakerLedger.Infrastructure  Database, CSV import, external services.
src/MakerLedger.Api             The web API that the Angular app calls.
client/                         The Angular web app.
tests/                          xUnit tests.
```

## Local setup

**You need:** [.NET 10 SDK](https://dotnet.microsoft.com/download), [Docker Desktop](https://www.docker.com/products/docker-desktop/), Git.

1. **Create your local `.env`** (it's git-ignored) and choose a strong password:

   ```powershell
   Copy-Item .env.example .env
   ```

   Then edit `MSSQL_SA_PASSWORD` in `.env`.

2. **Start SQL Server in Docker:**

   ```powershell
   docker compose up -d
   ```

3. **Give the API its connection string using user-secrets.** They're stored in your user profile, outside the repo. Use the same password as in `.env`:

   ```powershell
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,1433;Database=MakerLedger;User Id=sa;Password=YOUR_PASSWORD;TrustServerCertificate=True;Encrypt=True" --project src/MakerLedger.Api
   ```

   Optional: choose a password for the **demo user** (`demo@makerledger.test`, at least 10 characters). It gets two made-up demo shops:

   ```powershell
   dotnet user-secrets set "Seed:DemoUserPassword" "YOUR_DEMO_PASSWORD" --project src/MakerLedger.Api
   ```

   See [`src/MakerLedger.Api/secrets.example.json`](src/MakerLedger.Api/secrets.example.json) for the shape of every secret.

4. **Run the tests and the API.** Docker Desktop must be running: the integration tests start their own throwaway SQL Server container with [Testcontainers](https://dotnet.testcontainers.org/), and the first run downloads the image.

   ```powershell
   dotnet test
   dotnet run --project src/MakerLedger.Api --launch-profile http
   ```

5. **Check it works:**
   - <http://localhost:5101/health> should say `Healthy` (the API is running).
   - <http://localhost:5101/health/db> should say `Healthy` (the API can reach SQL Server).
   - <http://localhost:5101/swagger> opens **Swagger UI**, where you can try every endpoint.

When the API starts in Development, it automatically creates or upgrades the database (EF Core migrations) and, if you set a demo password, creates the demo user and its demo shops.

6. **Start the web app** (needs [Node.js](https://nodejs.org/) 22, 24 or 26), in a second terminal, while the API keeps running:

   ```powershell
   cd client
   npm install
   npm start
   ```

   Open <http://localhost:4200>, log in as the demo user or create an account, and try importing a file from [`samples/`](samples/).
   More detail in [`client/README.md`](client/README.md).

## Logging in

Accounts use **ASP.NET Core Identity** with a secure cookie:

| Endpoint | What it does |
|---|---|
| `POST /api/auth/register` | Create an account: `{ "email": "...", "password": "..." }` (10+ characters) |
| `POST /api/auth/login?useCookies=true` | Log in. The browser stores an HttpOnly, SameSite=Strict cookie |
| `POST /api/auth/logout` | Log out |
| `GET/POST/PUT/DELETE /api/shops` | Your shops. You only ever see your own; anyone else's answers 404 |

Five wrong passwords lock an account for 15 minutes.

## True profit (the fee engine)

MakerLedger works out what you **actually keep** from each sale, in CAD. It subtracts every Etsy fee, your materials and your postage. See **[docs/fee-model.md](docs/fee-model.md)** for the formula, default rates and sources.

| Endpoint | What it does |
|---|---|
| `POST /api/shops/{id}/profit/preview` | Profit calculator: try a price before listing it |
| `GET /api/shops/{id}/orders/{orderId}/profit` | Full fee breakdown for one order |
| `GET /api/fee-defaults` | The default Etsy rates (from `appsettings.json`) |
| `GET/POST/PUT/DELETE /api/shops/{id}/fee-schedules` | Your shop's own dated rates, for when Etsy changes its fees |

Foreign-currency orders are converted with the **Bank of Canada**'s daily rate. Rates are fetched once and stored, so an old order's profit never changes.

## Importing Etsy orders

In Etsy: **Shop Manager → Settings → Options → Download Data → Orders → "Order Items"**. Upload that CSV (or a file from [`samples/`](samples/)):

| Endpoint | What it does |
|---|---|
| `POST /api/shops/{id}/imports` | Upload a CSV (form field `file`, max 5 MB). Returns a report: orders added, duplicates skipped, unmatched products, problems |
| `GET /api/shops/{id}/imports` | Import history, newest first |

- **Safe to re-upload.** Orders already in the shop are skipped and counted, never doubled. That holds for the same file twice or overlapping date ranges. A unique index in the database backs this up.
- **All or nothing.** One import is one database transaction.
- **Forgiving, but honest.** Columns are found by name, not position. A bad row skips only its own order and is listed with its line number and the reason.
- **Products are matched by SKU, then by Etsy listing ID.** Unknown items are still imported (they're real sales) but flagged, so you can add the product.
- **Private by design.** Buyer names and addresses in the file are never read or stored.
- **Ready for the Etsy API.** The importer reads from an `IOrderSource` interface. The CSV reader is one implementation; an Etsy Open API v3 source can be added later without touching the importer.

## Inventory and low-stock alerts

Each product is one of three kinds, and a sale affects stock differently:

| Kind | Example | When it sells |
|---|---|---|
| **Made ahead** (physical, has a stock number) | Jade watches on a shelf | 1 unit comes off the shelf. Its materials were used when you **made** it (record that with *production*) |
| **Made to order** (physical, no stock number) | A custom watch | The materials in its recipe are used up |
| **Digital** | A printable art file | Nothing: no stock, but Etsy fees still apply |

- **Imports don't double-count old sales.** Each product and material remembers the day you last counted it. Sales dated before that day are already in your count, so importing a year of history won't wipe out your stock.
- **Every change is recorded** in the stock history: sale, production, restock or count. You can see how a number got where it is.
- **Alerts:** an item with a low-stock threshold raises **Low** at or below it, and **Out** at zero or below. Below zero means more were sold than you had, so your count needs fixing. Each import and stock change returns the alerts it *newly* caused. These will appear live on the dashboard in Phase 8.
- **Two changes at the same moment can't overwrite each other.** A `rowversion` column makes the database refuse the second one (HTTP 409, just retry).

| Endpoint | What it does |
|---|---|
| `GET/POST/PUT/DELETE /api/shops/{id}/products` | Products and their recipes. Sold products can't be deleted, only archived (`isActive: false`) |
| `GET/POST/PUT/DELETE /api/shops/{id}/materials` | Materials. One still used in a recipe can't be deleted |
| `POST /api/shops/{id}/products/{pid}/production` | "I made 5": product stock up, materials down |
| `POST /api/shops/{id}/products/{pid}/stock` and `.../materials/{mid}/stock` | `{"kind":"Restock","quantity":20}` adds; `{"kind":"Count","quantity":7}` sets |
| `GET /api/shops/{id}/stock/alerts` | Everything low or out right now |
| `GET /api/shops/{id}/stock/movements` | Stock history, newest first (`?productId=` / `?materialId=`) |

## Reports

All money is in CAD. Leave out `shopId` to combine **all your shops**. `from`/`to` are inclusive (`yyyy-MM-dd`) and default to the last 12 months.

| Endpoint | What it does |
|---|---|
| `GET /api/reports/summary` | Orders, units, revenue, fees (split by type), materials, postage, profit, margin |
| `GET /api/reports/profit-over-time?groupBy=Day\|Week\|Month` | Revenue vs profit per period. Weeks start Monday; empty periods show as zeros so charts don't skip them |
| `GET /api/reports/products` | Every product ranked by margin, plus the best and worst 5 |

How the numbers are made:
- **Same engine as single-order profit.** Every order goes through the same fee calculator, and a test checks the report agrees with valuing orders one by one, to the cent.
- **Fast for a year of orders.** Data loads in a few queries, and exchange rates are fetched **once per currency for the whole range**, not once per order.
- **Splitting an order between products.** Fees, shipping income and postage belong to the whole order, so they're shared by each item's share of the price. Materials stay with their own item. Rounding leftovers go to the last item, so products always add up exactly to the order.
- **Items with no matching product** still appear in the full list, by SKU or name, so no sale is hidden. They're left out of Best and Worst: their material cost is unknown, so their margin looks better than it is.
- **If an exchange rate is missing** (the Bank of Canada is down), those orders are left out and the report says how many, instead of failing.
- **Known simplification:** material cost uses each product's *current* recipe and material prices. If you change a price, old reports change too. Saving the cost on each order at import time is on the "what I'd build next" list.

## Live dashboard (SignalR)

The dashboard shows revenue vs true profit over time, the best and worst products by margin, and what's running low.
It **updates by itself**: import a CSV or count stock in one tab, and every other tab you have open reloads its numbers
and shows a toast like *"Clasp is running low: 2 piece left (Jade & Hour)"*.

How it works:
- The browser keeps one **SignalR** connection open to `/hubs/live` (WebSockets, with fallbacks). Only logged-in users
  can connect; the login cookie is checked when the connection starts.
- The server only **pushes**; the browser can't call anything through the hub, so it can't be used to change data.
- Messages go to **your own tabs only** (`Clients.User(userId)`), never to other users.
- One filter, `[LiveUpdates(area)]` on each controller, sends the messages after any successful change, so no endpoint can forget to:
  - `dataChanged` `{ shopId, area }`: pages reload what they show;
  - `stockAlerts` `{ shopId, alerts }`: when the change pushed something to or below its low-stock threshold.
- A live message is an extra, never the main result: if sending fails, the change is still saved and the request still succeeds.
- If the connection drops, the browser keeps retrying (quickly at first, then every 30 seconds), shows
  *Reconnecting…* in the top bar, and reloads the dashboard when it's back in case it missed something.

The charts are plain SVG/HTML (no chart library): two lines on one money axis with direct labels, a crosshair tooltip
you can also move with the arrow keys, a **Show table** view with every number, and colours checked for colour-blind safety.

## Database changes (EF Core migrations)

The `dotnet-ef` tool is pinned in `dotnet-tools.json`. Run `dotnet tool restore` once after cloning. Then, whenever you change an entity:

```powershell
dotnet ef migrations add DescribeYourChange --project src/MakerLedger.Infrastructure --startup-project src/MakerLedger.Api --output-dir Persistence/Migrations
```

A test (`Migrations_AreUpToDateWithTheModel`) fails if you forget to add a migration.

**Stop the database:** `docker compose down`. Your data is kept in a Docker volume. Add `-v` to wipe it.

## Secrets policy

No password, connection string or API key is ever committed. `.env` and user-secrets hold the real values, and the `*.example` files show what's needed.
