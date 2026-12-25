using Payment.Domain.Common;
using Payment.Domain.Payments.Events;

namespace Payment.Domain.Payments;

/// <summary>
/// The Payment aggregate root: one payment attempt for one order.
/// It starts as Pending and moves exactly once to Completed or Failed.
/// </summary>
public sealed class Payment : AggregateRoot
{
    private Payment(Guid id, Guid orderId, string customerId, decimal amount, DateTime createdAtUtc)
    {
        Id = id;
        OrderId = orderId;
        CustomerId = customerId;
        Amount = amount;
        CreatedAtUtc = createdAtUtc;
        Status = PaymentStatus.Pending;
    }

    public Guid Id { get; }
    public Guid OrderId { get; }
    public string CustomerId { get; }
    public decimal Amount { get; }
    public DateTime CreatedAtUtc { get; }
    public PaymentStatus Status { get; private set; }
    public DateTime? ProcessedAtUtc { get; private set; }

    /// <summary>Reference returned by the (simulated) payment provider when the charge succeeds.</summary>
    public string? TransactionReference { get; private set; }

    public string? FailureReason { get; private set; }

    /// <summary>Factory method: the only way to create a valid payment.</summary>
    public static Payment Start(Guid orderId, string customerId, decimal amount, DateTime nowUtc)
    {
        if (orderId == Guid.Empty)
            throw new DomainException("Order id is required.");
        if (string.IsNullOrWhiteSpace(customerId))
            throw new DomainException("Customer id is required.");
        if (amount < 0)
            throw new DomainException("Amount cannot be negative.");

        return new Payment(Guid.NewGuid(), orderId, customerId, amount, nowUtc);
    }

    /// <summary>The provider accepted the charge. Calling it twice is harmless.</summary>
    public void Complete(string transactionReference, DateTime nowUtc)
    {
        if (Status == PaymentStatus.Completed)
            return; // already done

        if (Status != PaymentStatus.Pending)
            throw new DomainException($"Payment {Id} cannot be completed because it is {Status}.");
        if (string.IsNullOrWhiteSpace(transactionReference))
            throw new DomainException("Transaction reference is required.");

        Status = PaymentStatus.Completed;
        TransactionReference = transactionReference;
        ProcessedAtUtc = nowUtc;

        Raise(new PaymentCompleted(Id, OrderId, Amount, nowUtc));
    }

    /// <summary>The provider declined the charge. Calling it twice is harmless.</summary>
    public void Fail(string reason, DateTime nowUtc)
    {
        if (Status == PaymentStatus.Failed)
            return;

        if (Status != PaymentStatus.Pending)
            throw new DomainException($"Payment {Id} cannot fail because it is {Status}.");

        Status = PaymentStatus.Failed;
        FailureReason = string.IsNullOrWhiteSpace(reason) ? "Declined" : reason;
        ProcessedAtUtc = nowUtc;

        Raise(new PaymentFailed(Id, OrderId, FailureReason, nowUtc));
    }
}
