using Microsoft.Extensions.Primitives;
using Inventory.Infrastructure.Observability;

namespace Inventory.Api.Observability;

/// <summary>
/// Gives every HTTP request a correlation id:
/// - taken from the X-Correlation-ID request header when the caller sent a valid one, otherwise a new id;
/// - added to every log line of the request (log scope "CorrelationId");
/// - made current (CorrelationContext), so events this request publishes carry it to the other services;
/// - returned in the X-Correlation-ID response header, so you can copy it and search for it in Kibana.
/// </summary>
public sealed class CorrelationIdMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = CorrelationContext.Sanitize(context.Request.Headers[CorrelationContext.HeaderName].FirstOrDefault())
                            ?? CorrelationContext.NewId();

        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationContext.HeaderName] = new StringValues(correlationId);
            return Task.CompletedTask;
        });

        using (CorrelationContext.Begin(correlationId))
        using (_logger.BeginScope(new Dictionary<string, object?> { [LogScopes.CorrelationId] = correlationId }))
        {
            await _next(context);
        }
    }
}
