using Inventory.Api;
using Inventory.Api.Observability;
using Inventory.Application;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Serilog -> console + Elasticsearch, correlation ids, health checks. See MONITORING.md.
builder.AddObservability("inventory-service");

// Composition root: the API project is the only place where all layers meet.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

var app = builder.Build();

// Create the SQLite database file, or upgrade it, by applying EF Core migrations at startup.
// Fine for a study project; in production you would usually run migrations as a separate deployment step.
await app.Services.ApplyDatabaseMigrationsAsync();

app.UseObservability(); // correlation id, one log line per request, /health endpoints
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.MapDevelopmentEndpoints();
    app.MapDeadLetterEndpoints(); // GET /admin/dead-letters and POST /admin/dead-letters/replay
    app.MapOutboxEndpoints();     // GET /admin/outbox and POST /admin/outbox/retry-failed
}

if (string.IsNullOrWhiteSpace(app.Configuration["ServiceBus:ConnectionString"]))
{
    app.Logger.LogWarning(
        "ServiceBus:ConnectionString is empty. OrderPlaced will not be consumed and inventory events will only be logged. See README.md.");
}

app.MapProductEndpoints();
app.MapReservationEndpoints();

await app.RunAsync();

// Lets an integration test project use WebApplicationFactory<Program> later.
public partial class Program;
