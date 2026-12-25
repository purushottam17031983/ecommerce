using Order.Application.Abstractions;
using Order.Application.IntegrationEvents;
using Order.Domain.Orders;
using Order.Domain.Orders.Events;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.Application.Orders;

public sealed record PlaceOrderCommand(string CustomerId, IReadOnlyList<OrderLineDto> Lines);

/// <summary>
/// Use case: place a new order.
/// 1. Build the aggregate (domain rules run here).
/// 2. Publish OrderPlaced through the event publisher port (this only queues it in the outbox).
/// 3. Save the order: the order and the queued event are stored in one transaction.
/// </summary>
public sealed class PlaceOrderHandler
{
    private readonly IOrderRepository _orders;
    private readonly IEventPublisher _publisher;
    private readonly IClock _clock;

    public PlaceOrderHandler(IOrderRepository orders, IEventPublisher publisher, IClock clock)
    {
        _orders = orders;
        _publisher = publisher;
        _clock = clock;
    }

    public async Task<Guid> HandleAsync(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        var lines = command.Lines.Select(l => new OrderLine(l.ProductId, l.Quantity, l.UnitPrice));
        var order = OrderEntity.Place(command.CustomerId, lines, _clock.UtcNow);

        // Translate domain events into public integration events.
        // With the Outbox pattern this only queues the event; it is stored by the save below,
        // in the same transaction as the order, and sent to Service Bus afterwards.
        foreach (var placed in order.DomainEvents.OfType<OrderPlaced>())
        {
            await _publisher.PublishAsync(
                new OrderPlacedIntegrationEvent(placed.EventId, placed.OccurredOnUtc, placed.OrderId, placed.CustomerId, placed.Total,
                    order.Lines.Select(l => new OrderPlacedLine(l.ProductId, l.Quantity, l.UnitPrice)).ToList()),
                cancellationToken);
        }

        await _orders.AddAsync(order, cancellationToken); // one transaction: order + outbox message

        order.ClearDomainEvents();
        return order.Id;
    }
}
