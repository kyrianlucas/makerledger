using MakerLedger.Infrastructure.Health;

var builder = WebApplication.CreateBuilder(args);

// ----- Services (things the app can use) -----
builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Health checks: "self" just proves the API is running; "sqlserver" proves the database is reachable.
builder.Services.AddHealthChecks()
    .AddCheck<SqlServerHealthCheck>("sqlserver", tags: ["db"]);

var app = builder.Build();

// ----- Middleware pipeline (what happens to each request, in order) -----
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // JSON description of the API at /openapi/v1.json
}

app.UseHttpsRedirection();
app.UseAuthorization();

app.MapControllers();

// GET /health    -> is the API process alive? (runs no checks, so it never touches the database)
// GET /health/db -> can the API reach SQL Server?
app.MapHealthChecks("/health", new() { Predicate = _ => false });
app.MapHealthChecks("/health/db", new() { Predicate = check => check.Tags.Contains("db") });

await app.RunAsync();

// Makes the auto-generated Program class visible to the integration tests (WebApplicationFactory<Program>).
public partial class Program;
