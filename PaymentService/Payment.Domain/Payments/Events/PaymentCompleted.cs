using Payment.Domain.Common;

namespace Payment.Domain.Payments.Events;

public sealed record PaymentCompleted(Guid PaymentId, Guid OrderId, decimal Amount, DateTime OccurredOnUtc) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
