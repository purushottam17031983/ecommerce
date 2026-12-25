using Payment.Domain.Common;

namespace Payment.Domain.Payments.Events;

public sealed record PaymentFailed(Guid PaymentId, Guid OrderId, string Reason, DateTime OccurredOnUtc) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
