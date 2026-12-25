namespace Payment.Application.IntegrationEvents;

/// <summary>
/// Incoming: published by the Order service to the "order-events" topic.
/// Each service keeps its own copy of the contract instead of sharing a DLL, so the services
/// can be built and deployed independently. The JSON shape must match the Order service's record.
/// </summary>
public sealed record OrderPlacedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid OrderId,
    string CustomerId,
    decimal Total) : IIntegrationEvent
{
    public string EventType => "OrderPlaced";
}
