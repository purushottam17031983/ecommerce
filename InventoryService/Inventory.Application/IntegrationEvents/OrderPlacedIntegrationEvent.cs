namespace Inventory.Application.IntegrationEvents;

/// <summary>
/// Incoming: published by the Order service to the "order-events" topic.
/// Each service keeps its own copy of the contract instead of sharing a DLL, so the services
/// can be built and deployed independently. The JSON shape must match the Order service's record.
/// </summary>
/// <param name="Lines">
/// The products in the order; Inventory reserves stock from them. The Order service sends them
/// (it also sends unitPrice, which Inventory ignores). Nullable so a message from an older Order
/// service without lines can still be read: Inventory then rejects the reservation.
/// </param>
public sealed record OrderPlacedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid OrderId,
    string CustomerId,
    decimal Total,
    IReadOnlyList<OrderPlacedLine>? Lines = null) : IIntegrationEvent
{
    public string EventType => "OrderPlaced";
}

public sealed record OrderPlacedLine(string ProductId, int Quantity);
