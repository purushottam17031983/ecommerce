using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using Inventory.Infrastructure.Outbox;

namespace Inventory.Infrastructure.Observability;

/// <summary>
/// Log scopes add properties to every log line written inside them. Serilog (configured in the Api project)
/// turns them into fields in Elasticsearch, so in Kibana you can filter on e.g. CorrelationId or OrderId.
///
/// This code only uses Microsoft.Extensions.Logging (ILogger.BeginScope), so Infrastructure does not depend on Serilog.
/// </summary>
public static class LogScopes
{
    public const string CorrelationId = "CorrelationId";
    public const string OrderId = "OrderId";
    public const string MessageId = "MessageId";
    public const string EventType = "EventType";

    /// <summary>
    /// For a received Service Bus message: makes its correlation id the current one (so events published while
    /// handling it carry the same id) and opens a log scope with CorrelationId, MessageId and EventType.
    /// A message without a CorrelationId (sent by some other tool) starts a new chain with its own MessageId.
    /// </summary>
    public static IDisposable ForIncomingMessage(ILogger logger, ServiceBusReceivedMessage message)
    {
        var correlationId = CorrelationContext.Sanitize(message.CorrelationId)
                            ?? CorrelationContext.Sanitize(message.MessageId)
                            ?? CorrelationContext.NewId();

        var context = CorrelationContext.Begin(correlationId);
        var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            [CorrelationId] = correlationId,
            [MessageId] = message.MessageId,
            [EventType] = message.Subject
        });
        return new Both(scope, context);
    }

    /// <summary>For an outbox message being sent: CorrelationId, MessageId, EventType and, if the event has one, OrderId.</summary>
    public static IDisposable? ForOutboxMessage(ILogger logger, OutboxMessage message)
    {
        var properties = new Dictionary<string, object?>
        {
            [MessageId] = message.Id,
            [EventType] = message.EventType
        };
        if (message.CorrelationId is not null)
            properties[CorrelationId] = message.CorrelationId;
        if (TryReadOrderId(message.Content) is { } orderId)
            properties[OrderId] = orderId;

        return logger.BeginScope(properties);
    }

    /// <summary>Adds OrderId to every log line until disposed.</summary>
    public static IDisposable? ForOrder(ILogger logger, Guid orderId) =>
        logger.BeginScope(new Dictionary<string, object?> { [OrderId] = orderId });

    /// <summary>Every integration event in this system has an "orderId" property; read it without knowing the event type.</summary>
    public static Guid? TryReadOrderId(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty("orderId", out var value)
                   && value.TryGetGuid(out var orderId)
                ? orderId
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed class Both : IDisposable
    {
        private readonly IDisposable? _first;
        private readonly IDisposable _second;
        public Both(IDisposable? first, IDisposable second) { _first = first; _second = second; }
        public void Dispose()
        {
            _first?.Dispose();
            _second.Dispose();
        }
    }
}
