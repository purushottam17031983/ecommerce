using Inventory.Domain.Common;

namespace Inventory.Domain.Reservations.Events;

public sealed record StockReservationFailed(Guid ReservationId, Guid OrderId, string Reason, DateTime OccurredOnUtc) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
