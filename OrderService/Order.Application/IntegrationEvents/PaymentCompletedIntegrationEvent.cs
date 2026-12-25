namespace Order.Application.IntegrationEvents;

/// <summary>Incoming: sent by the Payment service when a payment succeeds.</summary>
public sealed record PaymentCompletedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid OrderId,
    string PaymentId,
    decimal Amount) : IIntegrationEvent
{
    public string EventType => "PaymentCompleted";
}
