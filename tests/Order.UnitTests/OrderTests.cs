using Order.Domain.Common;
using Order.Domain.Orders;
using Order.Domain.Orders.Events;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.UnitTests;

public class OrderTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

    private static OrderEntity NewOrder() =>
        OrderEntity.Place("customer-1", new[] { new OrderLine("p1", 2, 10m), new OrderLine("p2", 1, 5m) }, Now);

    [Fact]
    public void Place_calculates_total_and_raises_OrderPlaced()
    {
        var order = NewOrder();

        Assert.Equal(25m, order.Total);
        Assert.Equal(OrderStatus.Placed, order.Status);
        var placed = Assert.Single(order.DomainEvents.OfType<OrderPlaced>());
        Assert.Equal(order.Id, placed.OrderId);
        Assert.Equal(25m, placed.Total);
    }

    [Fact]
    public void Place_without_lines_is_rejected()
    {
        Assert.Throws<DomainException>(() => OrderEntity.Place("customer-1", Array.Empty<OrderLine>(), Now));
    }

    [Fact]
    public void OrderLine_with_zero_quantity_is_rejected()
    {
        Assert.Throws<DomainException>(() => new OrderLine("p1", 0, 10m));
    }

    [Fact]
    public void MarkAsPaid_sets_status_and_is_idempotent()
    {
        var order = NewOrder();

        order.MarkAsPaid("pay-1", 25m, Now);
        order.MarkAsPaid("pay-1", 25m, Now); // duplicate delivery from Service Bus

        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal("pay-1", order.PaymentId);
        Assert.Single(order.DomainEvents.OfType<OrderPaid>());
    }

    [Fact]
    public void MarkAsPaid_with_wrong_amount_is_rejected()
    {
        var order = NewOrder();

        Assert.Throws<DomainException>(() => order.MarkAsPaid("pay-1", 10m, Now));
        Assert.Equal(OrderStatus.Placed, order.Status);
    }
}
