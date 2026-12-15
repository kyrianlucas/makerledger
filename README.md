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

   See [`src/MakerLedger.Api/secrets.example.json`](src/MakerLedger.Api/secrets.example.json) for the shape of every secret.

4. **Run the tests and the API:**

   ```powershell
   dotnet test
   dotnet run --project src/MakerLedger.Api --launch-profile http
   ```

5. **Check it works:**
   - <http://localhost:5101/health> should say `Healthy` (the API is running).
   - <http://localhost:5101/health/db> should say `Healthy` (the API can reach SQL Server).

When the API starts in Development, it automatically creates or upgrades the database (EF Core migrations) and adds two **demo shops**. They're made up, so you have something to look at.

## Database changes (EF Core migrations)

The `dotnet-ef` tool is pinned in `dotnet-tools.json`. Run `dotnet tool restore` once after cloning. Then, whenever you change an entity:

```powershell
dotnet ef migrations add DescribeYourChange --project src/MakerLedger.Infrastructure --startup-project src/MakerLedger.Api --output-dir Persistence/Migrations
```

A test (`Migrations_AreUpToDateWithTheModel`) fails if you forget to add a migration.

**Stop the database:** `docker compose down`. Your data is kept in a Docker volume. Add `-v` to wipe it.

## Secrets policy

No password, connection string or API key is ever committed. `.env` and user-secrets hold the real values, and the `*.example` files show what's needed.
