using Order.Application.Abstractions;

namespace Order.Application.Orders;

/// <summary>Query: read one order.</summary>
public sealed class GetOrderHandler
{
    private readonly IOrderRepository _orders;

    public GetOrderHandler(IOrderRepository orders) => _orders = orders;

    public async Task<OrderDto?> HandleAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await _orders.GetByIdAsync(orderId, cancellationToken);
        return order is null ? null : OrderDto.From(order);
    }
}
