namespace Payment.Application.IntegrationEvents;

/// <summary>
/// A message that crosses a service boundary. Unlike a domain event, it is a public
/// contract: other teams depend on its shape, so change it carefully.
/// </summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }
    DateTime OccurredOnUtc { get; }

    /// <summary>Stable name written to the Service Bus message Subject, e.g. "PaymentCompleted".</summary>
    string EventType { get; }
}
