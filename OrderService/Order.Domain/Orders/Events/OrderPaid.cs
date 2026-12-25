using Order.Domain.Common;

namespace Order.Domain.Orders.Events;

public sealed record OrderPaid(Guid OrderId, string PaymentId, DateTime OccurredOnUtc) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
