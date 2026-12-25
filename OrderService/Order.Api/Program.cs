using Order.Api;
using Order.Api.Observability;
using Order.Application;
using Order.Infrastructure;
using Order.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Serilog -> console + Elasticsearch, correlation ids, health checks. See MONITORING.md.
builder.AddObservability("order-service");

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
    app.MapDeadLetterEndpoints(); // GET /admin/dead-letters and POST /admin/dead-letters/replay
    app.MapOutboxEndpoints();     // GET /admin/outbox and POST /admin/outbox/retry-failed
}

if (string.IsNullOrWhiteSpace(app.Configuration["ServiceBus:ConnectionString"]))
{
    app.Logger.LogWarning(
        "ServiceBus:ConnectionString is empty. Events will only be logged and PaymentCompleted will not be consumed. See README.md.");
}

app.MapOrderEndpoints();

await app.RunAsync();

// Lets an integration test project use WebApplicationFactory<Program> later.
public partial class Program;
