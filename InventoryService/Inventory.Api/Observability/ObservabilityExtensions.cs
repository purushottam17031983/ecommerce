using Elastic.Channels;
using Elastic.CommonSchema.Serilog;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Serilog.Sinks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using Serilog.Events;
using Inventory.Infrastructure.Observability;

namespace Inventory.Api.Observability;

/// <summary>
/// Logging, correlation and health checks for this service. Program.cs calls AddObservability and UseObservability.
///
/// Logging pipeline: the app logs through ILogger as before -> Serilog -> (1) the console and
/// (2) Elasticsearch, as ECS (Elastic Common Schema) JSON documents -> Kibana shows them.
/// </summary>
public static class ObservabilityExtensions
{
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder, string serviceName)
    {
        var elasticsearch = builder.Configuration.GetSection(ElasticsearchLoggingOptions.SectionName)
            .Get<ElasticsearchLoggingOptions>() ?? new ElasticsearchLoggingOptions();

        builder.Host.UseSerilog((context, services, logger) =>
        {
            logger
                .ReadFrom.Configuration(context.Configuration)   // minimum levels from the "Serilog" section
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()                          // log scopes: CorrelationId, OrderId, MessageId, ...
                .Enrich.WithProperty("ServiceName", serviceName)
                .Enrich.With<LogEventShaping.GuidsAsText>()       // ids as text -> labels.* fields (see LogEventShaping)
                .WriteTo.Console(outputTemplate:
                    "[{Timestamp:HH:mm:ss} {Level:u3}] {ServiceName} {CorrelationId} {Message:lj}{NewLine}{Exception}");

            if (!elasticsearch.Enabled)
                return;

            // Ships logs in batches, in the background. If Elasticsearch is not running, the app keeps
            // working; the batches that cannot be sent are dropped (a study setup, not a guaranteed audit log).
            logger.WriteTo.Elasticsearch(new[] { new Uri(elasticsearch.Url) }, options =>
            {
                options.DataStream = new DataStreamName("logs", elasticsearch.Dataset, elasticsearch.Namespace);
                // Elasticsearch already has an index template for logs-*-* data streams, so nothing to create.
                options.BootstrapMethod = BootstrapMethod.None;
                options.TextFormatting = new EcsTextFormatterConfiguration<LogEventEcsDocument>
                {
                    // service.name (a standard ECS field Kibana knows) and a cleaner message text.
                    MapCustom = (document, logEvent) => LogEventShaping.Shape(
                        document, logEvent, serviceName, context.HostingEnvironment.EnvironmentName)
                };
                options.ConfigureChannel = channel =>
                {
                    channel.BufferOptions = new BufferOptions
                    {
                        ExportMaxConcurrency = 1,
                        OutboundBufferMaxLifetime = TimeSpan.FromSeconds(2) // logs show up in Kibana within a few seconds
                    };
                };
            });
        });

        // Basic checks + the Infrastructure ones (database, outbox).
        builder.Services.AddHealthChecks();
        builder.Services.AddInfrastructureHealthChecks();

        return builder;
    }

    public static WebApplication UseObservability(this WebApplication app)
    {
        // First, so everything after it (including the request log line) has the CorrelationId.
        app.UseMiddleware<CorrelationIdMiddleware>();

        // One log line per HTTP request ("HTTP GET /orders/... responded 200 in 12 ms"),
        // instead of the many lines ASP.NET Core writes by default.
        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = (http, _, exception) =>
                exception is not null || http.Response.StatusCode >= 500 ? LogEventLevel.Error
                : http.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Debug // health probes are noisy
                : LogEventLevel.Information;

            options.EnrichDiagnosticContext = (diagnostics, http) =>
            {
                // Routes like /payments/by-order/{orderId} -> OrderId field.
                if (Guid.TryParse(http.GetRouteValue("orderId")?.ToString(), out var orderId))
                    diagnostics.Set(LogScopes.OrderId, orderId);
            };
        });

        // /health/live: is the process up? (no checks run)
        // /health/ready: can it do its work? (database, outbox)
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(InfrastructureHealthChecks.ReadyTag),
            ResponseWriter = WriteJsonAsync
        });
        app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = WriteJsonAsync });

        return app;
    }

    /// <summary>Health result as JSON, showing each check, instead of the plain word "Healthy".</summary>
    private static Task WriteJsonAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            durationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
            checks = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new
                {
                    status = entry.Value.Status.ToString(),
                    description = entry.Value.Description,
                    data = entry.Value.Data,
                    error = entry.Value.Exception?.Message
                })
        });
    }
}
