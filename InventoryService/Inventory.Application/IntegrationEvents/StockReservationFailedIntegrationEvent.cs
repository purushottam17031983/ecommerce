namespace Inventory.Application.IntegrationEvents;

/// <summary>
/// Outgoing: published to the "inventory-events" topic when an order cannot be reserved
/// (unknown product, not enough stock, no lines). Nothing was reserved for the order.
/// </summary>
public sealed record StockReservationFailedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid OrderId,
    Guid ReservationId,
    string Reason) : IIntegrationEvent
{
    public string EventType => "StockReservationFailed";
}
