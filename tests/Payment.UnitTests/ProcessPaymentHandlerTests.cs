using Payment.Application.IntegrationEvents;
using Payment.Application.Payments;
using Payment.Domain.Payments;
using Payment.UnitTests.Fakes;

namespace Payment.UnitTests;

public class ProcessPaymentHandlerTests
{
    private readonly FakePaymentRepository _repository = new();
    private readonly FakePaymentGateway _gateway = new();
    private readonly FakeEventPublisher _publisher = new();
    private readonly FixedClock _clock = new();

    private ProcessPaymentHandler NewHandler() => new(_repository, _gateway, _publisher, _clock);

    [Fact]
    public async Task Approved_charge_is_saved_and_publishes_PaymentCompleted()
    {
        var orderId = Guid.NewGuid();

        var result = await NewHandler().HandleAsync(new ProcessPaymentCommand(orderId, "customer-1", 45.5m), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, result.Status);
        Assert.Equal(PaymentStatus.Completed, _repository.Payments[result.PaymentId].Status);
        var evt = Assert.IsType<PaymentCompletedIntegrationEvent>(Assert.Single(_publisher.Published));
        Assert.Equal(orderId, evt.OrderId);
        Assert.Equal(result.PaymentId.ToString(), evt.PaymentId);
        Assert.Equal(45.5m, evt.Amount); // must equal the order total for the Order service to accept it
        Assert.Equal("PaymentCompleted", evt.EventType);
    }

    [Fact]
    public async Task Declined_charge_is_saved_as_failed_and_publishes_nothing()
    {
        _gateway.Approve = false;

        var result = await NewHandler().HandleAsync(new ProcessPaymentCommand(Guid.NewGuid(), "customer-1", 10m), CancellationToken.None);

        Assert.Equal(PaymentStatus.Failed, result.Status);
        Assert.Equal("Card declined", _repository.Payments[result.PaymentId].FailureReason);
        Assert.Empty(_publisher.Published);
    }

    [Fact]
    public async Task Duplicate_OrderPlaced_does_not_charge_twice_but_publishes_same_payment_again()
    {
        var command = new ProcessPaymentCommand(Guid.NewGuid(), "customer-1", 10m);
        var handler = NewHandler();

        var first = await handler.HandleAsync(command, CancellationToken.None);
        var second = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(first.PaymentId, second.PaymentId);
        Assert.Single(_gateway.Charges);
        Assert.Single(_repository.Payments);
        Assert.Equal(2, _publisher.Published.Count);
        Assert.All(_publisher.Published.Cast<PaymentCompletedIntegrationEvent>(),
            e => Assert.Equal(first.PaymentId.ToString(), e.PaymentId));
    }
}
