using System.Text.Json;
using Inventory.Application.IntegrationEvents;
using Inventory.Infrastructure.Messaging;

namespace Inventory.Infrastructure.Outbox;

/// <summary>
/// One integration event waiting to be sent, stored as a row in this service's own database.
/// It is written in the SAME transaction as the business change (the reservation and the stock levels), so either both are saved or neither.
/// The OutboxDispatcher reads unsent rows and publishes them to Service Bus.
/// </summary>
public sealed class OutboxMessage
{
    private OutboxMessage() { } // for EF Core

    /// <summary>The event id. Also used as the Service Bus MessageId, so a resend is dropped as a duplicate.</summary>
    public Guid Id { get; private set; }

    /// <summary>"StockReserved" etc. Becomes the Service Bus Subject.</summary>
    public string EventType { get; private set; } = string.Empty;

    /// <summary>The event serialized as JSON, exactly the bytes that go on the wire.</summary>
    public string Content { get; private set; } = string.Empty;

    public DateTime OccurredOnUtc { get; private set; }

    /// <summary>Null until it was sent. A row with a value here is done.</summary>
    public DateTime? ProcessedOnUtc { get; private set; }

    /// <summary>Failed send attempts so far. After OutboxOptions.MaxAttempts the dispatcher stops trying.</summary>
    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>
    /// The correlation id of the request or message that produced this event (see Observability/CorrelationContext).
    /// Sent as the Service Bus CorrelationId, so the next service logs under the same id.
    /// </summary>
    public string? CorrelationId { get; private set; }

    public static OutboxMessage From(IIntegrationEvent integrationEvent, string? correlationId = null) => new()
    {
        Id = integrationEvent.EventId,
        EventType = integrationEvent.EventType,
        // Serialize with the runtime type so all properties of the concrete event are included.
        Content = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), MessagingJson.Options),
        OccurredOnUtc = integrationEvent.OccurredOnUtc,
        CorrelationId = correlationId
    };

    public void MarkSent(DateTime nowUtc)
    {
        ProcessedOnUtc = nowUtc;
        LastError = null;
    }

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error.Length <= 1000 ? error : error[..1000];
    }

    /// <summary>Give a message that ran out of attempts a fresh start (used by POST /admin/outbox/retry-failed).</summary>
    public void ResetAttempts() => Attempts = 0;
}
