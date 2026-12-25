namespace Payment.Application.IntegrationEvents;

/// <summary>
/// Outgoing: published to the "payment-events" topic when a payment succeeds.
/// The Order service's PaymentCompletedConsumer reads it, so keep this shape in sync with
/// Order.Application.IntegrationEvents.PaymentCompletedIntegrationEvent.
/// Amount must equal the order total, otherwise the Order service rejects it.
/// </summary>
public sealed record PaymentCompletedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid OrderId,
    string PaymentId,
    decimal Amount) : IIntegrationEvent
{
    public string EventType => "PaymentCompleted";
}
