namespace Inventory.Application.IntegrationEvents;

/// <summary>Outgoing: published to the "inventory-events" topic when every line of an order is reserved.</summary>
public sealed record StockReservedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid OrderId,
    Guid ReservationId,
    IReadOnlyList<ReservedLine> Lines) : IIntegrationEvent
{
    public string EventType => "StockReserved";
}

public sealed record ReservedLine(string ProductId, int Quantity);
