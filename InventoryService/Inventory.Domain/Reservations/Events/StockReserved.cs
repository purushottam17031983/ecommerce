using Inventory.Domain.Common;

namespace Inventory.Domain.Reservations.Events;

public sealed record StockReserved(Guid ReservationId, Guid OrderId, IReadOnlyList<ReservationLine> Lines, DateTime OccurredOnUtc) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
