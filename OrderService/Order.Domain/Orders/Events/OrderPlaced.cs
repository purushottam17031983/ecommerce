using Order.Domain.Common;

namespace Order.Domain.Orders.Events;

public sealed record OrderPlaced(Guid OrderId, string CustomerId, decimal Total, DateTime OccurredOnUtc) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
