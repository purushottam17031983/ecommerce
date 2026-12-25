using Order.Application.Orders;
using Order.Domain.Orders;
using Order.UnitTests.Fakes;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.UnitTests;

public class MarkOrderPaidHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly FixedClock _clock = new();

    [Fact]
    public async Task Marks_existing_order_as_paid()
    {
        var order = OrderEntity.Place("customer-1", new[] { new OrderLine("p1", 1, 30m) }, _clock.UtcNow);
        await _repository.AddAsync(order, CancellationToken.None);
        var handler = new MarkOrderPaidHandler(_repository, _clock);

        var result = await handler.HandleAsync(new MarkOrderPaidCommand(order.Id, "pay-9", 30m), CancellationToken.None);

        Assert.Equal(MarkOrderPaidResult.Paid, result);
        Assert.Equal(OrderStatus.Paid, _repository.Orders[order.Id].Status);
    }

    [Fact]
    public async Task Unknown_order_returns_OrderNotFound()
    {
        var handler = new MarkOrderPaidHandler(_repository, _clock);

        var result = await handler.HandleAsync(new MarkOrderPaidCommand(Guid.NewGuid(), "pay-9", 30m), CancellationToken.None);

        Assert.Equal(MarkOrderPaidResult.OrderNotFound, result);
    }
}
