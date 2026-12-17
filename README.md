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

## Database changes (EF Core migrations)

The `dotnet-ef` tool is pinned in `dotnet-tools.json`. Run `dotnet tool restore` once after cloning. Then, whenever you change an entity:

```powershell
dotnet ef migrations add DescribeYourChange --project src/MakerLedger.Infrastructure --startup-project src/MakerLedger.Api --output-dir Persistence/Migrations
```

A test (`Migrations_AreUpToDateWithTheModel`) fails if you forget to add a migration.

**Stop the database:** `docker compose down`. Your data is kept in a Docker volume. Add `-v` to wipe it.

## Secrets policy

No password, connection string or API key is ever committed. `.env` and user-secrets hold the real values, and the `*.example` files show what's needed.
