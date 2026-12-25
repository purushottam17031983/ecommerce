using Payment.Application.Abstractions;
using Payment.Application.IntegrationEvents;
using Payment.Domain.Payments;
using Payment.Domain.Payments.Events;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.Application.Payments;

public sealed record ProcessPaymentCommand(Guid OrderId, string CustomerId, decimal Amount);

public sealed record ProcessPaymentResult(Guid PaymentId, PaymentStatus Status);

/// <summary>
/// Use case: called by the OrderPlaced consumer to charge the customer for an order.
/// 1. Find or create the Payment for the order (one payment per order).
/// 2. Ask the payment gateway port to charge it.
/// 3. If it succeeded, publish PaymentCompleted (this only queues it in the outbox).
/// 4. Save the outcome: the payment and the queued event are stored in one transaction.
/// </summary>
public sealed class ProcessPaymentHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IPaymentGateway _gateway;
    private readonly IEventPublisher _publisher;
    private readonly IClock _clock;

    public ProcessPaymentHandler(IPaymentRepository payments, IPaymentGateway gateway, IEventPublisher publisher, IClock clock)
    {
        _payments = payments;
        _gateway = gateway;
        _publisher = publisher;
        _clock = clock;
    }

    public async Task<ProcessPaymentResult> HandleAsync(ProcessPaymentCommand command, CancellationToken cancellationToken)
    {
        // Service Bus delivers "at least once", so the same OrderPlaced can arrive twice.
        var payment = await _payments.GetByOrderIdAsync(command.OrderId, cancellationToken);

        if (payment is null)
        {
            payment = PaymentEntity.Start(command.OrderId, command.CustomerId, command.Amount, _clock.UtcNow);
            await _payments.AddAsync(payment, cancellationToken); // saved as Pending before we charge
        }
        else if (payment.Status == PaymentStatus.Completed)
        {
            // Already charged. Publish again to be safe: the Order service ignores a repeat of the same PaymentId.
            // The save stores the queued event (nothing else changed on the payment).
            await PublishCompletedAsync(payment, Guid.NewGuid(), payment.ProcessedAtUtc ?? _clock.UtcNow, cancellationToken);
            await _payments.UpdateAsync(payment, cancellationToken);
            return new ProcessPaymentResult(payment.Id, payment.Status);
        }
        else if (payment.Status == PaymentStatus.Failed)
        {
            return new ProcessPaymentResult(payment.Id, payment.Status); // declined before; do not retry
        }

        // Pending: either new, or a previous attempt crashed before saving the outcome.
        var charge = await _gateway.ChargeAsync(
            new ChargeRequest(payment.Id, payment.OrderId, payment.CustomerId, payment.Amount), cancellationToken);

        if (charge.Succeeded)
            payment.Complete(charge.TransactionReference!, _clock.UtcNow);
        else
            payment.Fail(charge.FailureReason ?? "Declined", _clock.UtcNow);

        // Translate domain events into public integration events. With the Outbox pattern this only
        // queues the event; the save below stores it in the same transaction as the payment.
        foreach (var completed in payment.DomainEvents.OfType<PaymentCompleted>())
            await PublishCompletedAsync(payment, completed.EventId, completed.OccurredOnUtc, cancellationToken);

        await _payments.UpdateAsync(payment, cancellationToken); // one transaction: payment + outbox message

        // PaymentFailed is not published: the Order service has no handler for it yet.
        payment.ClearDomainEvents();
        return new ProcessPaymentResult(payment.Id, payment.Status);
    }

    private Task PublishCompletedAsync(PaymentEntity payment, Guid eventId, DateTime occurredOnUtc, CancellationToken cancellationToken) =>
        _publisher.PublishAsync(
            new PaymentCompletedIntegrationEvent(eventId, occurredOnUtc, payment.OrderId, payment.Id.ToString(), payment.Amount),
            cancellationToken);
}
