using Payment.Domain.Common;
using Payment.Domain.Payments;
using Payment.Domain.Payments.Events;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.UnitTests;

public class PaymentTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

    private static PaymentEntity NewPayment() => PaymentEntity.Start(Guid.NewGuid(), "customer-1", 25m, Now);

    [Fact]
    public void Start_creates_pending_payment_without_events()
    {
        var payment = NewPayment();

        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Equal(25m, payment.Amount);
        Assert.Empty(payment.DomainEvents);
    }

    [Fact]
    public void Start_with_negative_amount_is_rejected()
    {
        Assert.Throws<DomainException>(() => PaymentEntity.Start(Guid.NewGuid(), "customer-1", -1m, Now));
    }

    [Fact]
    public void Start_without_order_is_rejected()
    {
        Assert.Throws<DomainException>(() => PaymentEntity.Start(Guid.Empty, "customer-1", 10m, Now));
    }

    [Fact]
    public void Complete_sets_status_and_is_idempotent()
    {
        var payment = NewPayment();

        payment.Complete("TX-1", Now);
        payment.Complete("TX-1", Now); // duplicate call

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal("TX-1", payment.TransactionReference);
        var completed = Assert.Single(payment.DomainEvents.OfType<PaymentCompleted>());
        Assert.Equal(payment.OrderId, completed.OrderId);
        Assert.Equal(25m, completed.Amount);
    }

    [Fact]
    public void Failed_payment_cannot_be_completed()
    {
        var payment = NewPayment();
        payment.Fail("Card declined", Now);

        Assert.Throws<DomainException>(() => payment.Complete("TX-1", Now));
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal("Card declined", payment.FailureReason);
    }
}
