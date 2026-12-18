using MakerLedger.Api.Auth;
using MakerLedger.Api.Development;
using MakerLedger.Api.Live;
using MakerLedger.Infrastructure;
using MakerLedger.Infrastructure.Health;

var builder = WebApplication.CreateBuilder(args);

// ----- Services (things the app can use) -----
builder.Services.AddControllers()
    // Send enums as readable text ("Transaction") instead of numbers (1).
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddMakerLedgerAuth(builder.Environment);

// SignalR: the live connection that pushes "something changed" and stock alerts to open browser tabs.
builder.Services.AddSignalR()
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddSingleton<LiveNotifier>();

// Health checks: "sqlserver" proves the database server is reachable.
builder.Services.AddHealthChecks()
    .AddCheck<SqlServerHealthCheck>("sqlserver", tags: ["db"]);

var app = builder.Build();

// ----- Development only: database + demo data, and the API explorer -----
if (app.Environment.IsDevelopment())
{
    await DevelopmentSetup.RunAsync(app);

    app.MapOpenApi(); // machine-readable API description at /openapi/v1.json
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "MakerLedger API")); // clickable UI at /swagger
}

// ----- Middleware pipeline (what happens to each request, in order) -----
app.UseHttpsRedirection();
app.UseAuthentication(); // who are you? (reads the login cookie)
app.UseAuthorization();  // are you allowed? (checks [Authorize])

app.MapMakerLedgerAuth();
app.MapControllers();
app.MapHub<LiveHub>(LiveHub.Path); // the live connection, for logged-in users only

// GET /health    -> is the API process alive? (runs no checks, so it never touches the database)
// GET /health/db -> can the API reach SQL Server?
app.MapHealthChecks("/health", new() { Predicate = _ => false });
app.MapHealthChecks("/health/db", new() { Predicate = check => check.Tags.Contains("db") });

await app.RunAsync();

// Makes the auto-generated Program class visible to the integration tests (WebApplicationFactory<Program>).
public partial class Program;
