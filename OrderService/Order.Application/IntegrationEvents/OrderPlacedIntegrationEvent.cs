namespace Order.Application.IntegrationEvents;

/// <summary>
/// Outgoing: published to the "order-events" topic when an order is placed.
/// Read by the Payment service (uses total) and the Inventory service (uses lines).
/// </summary>
public sealed record OrderPlacedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid OrderId,
    string CustomerId,
    decimal Total,
    IReadOnlyList<OrderPlacedLine> Lines) : IIntegrationEvent
{
    public string EventType => "OrderPlaced";
}

/// <summary>One order line as it travels in OrderPlaced. Added for the Inventory service; consumers that do not need it ignore it.</summary>
public sealed record OrderPlacedLine(string ProductId, int Quantity, decimal UnitPrice);
