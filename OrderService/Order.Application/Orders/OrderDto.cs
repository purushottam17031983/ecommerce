using OrderEntity = Order.Domain.Orders.Order;

namespace Order.Application.Orders;

public sealed record OrderLineDto(string ProductId, int Quantity, decimal UnitPrice);

public sealed record OrderDto(
    Guid Id,
    string CustomerId,
    string Status,
    decimal Total,
    DateTime CreatedAtUtc,
    DateTime? PaidAtUtc,
    IReadOnlyList<OrderLineDto> Lines)
{
    public static OrderDto From(OrderEntity order) => new(
        order.Id,
        order.CustomerId,
        order.Status.ToString(),
        order.Total,
        order.CreatedAtUtc,
        order.PaidAtUtc,
        order.Lines.Select(l => new OrderLineDto(l.ProductId, l.Quantity, l.UnitPrice)).ToList());
}
