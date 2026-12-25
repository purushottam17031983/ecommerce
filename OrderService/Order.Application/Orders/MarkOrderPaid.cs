using Order.Application.Abstractions;

namespace Order.Application.Orders;

public sealed record MarkOrderPaidCommand(Guid OrderId, string PaymentId, decimal Amount);

public enum MarkOrderPaidResult
{
    Paid,
    OrderNotFound
}

/// <summary>Use case: called by the PaymentCompleted consumer to mark an order as paid.</summary>
public sealed class MarkOrderPaidHandler
{
    private readonly IOrderRepository _orders;
    private readonly IClock _clock;

    public MarkOrderPaidHandler(IOrderRepository orders, IClock clock)
    {
        _orders = orders;
        _clock = clock;
    }

    public async Task<MarkOrderPaidResult> HandleAsync(MarkOrderPaidCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.GetByIdAsync(command.OrderId, cancellationToken);
        if (order is null)
            return MarkOrderPaidResult.OrderNotFound;

        order.MarkAsPaid(command.PaymentId, command.Amount, _clock.UtcNow);
        await _orders.UpdateAsync(order, cancellationToken);
        order.ClearDomainEvents();

        return MarkOrderPaidResult.Paid;
    }
}
