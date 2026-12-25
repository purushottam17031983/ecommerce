using Order.Application.IntegrationEvents;
using Order.Application.Orders;
using Order.Domain.Common;
using Order.UnitTests.Fakes;

namespace Order.UnitTests;

public class PlaceOrderHandlerTests
{
    private readonly FakeOrderRepository _repository = new();
    private readonly FakeEventPublisher _publisher = new();
    private readonly FixedClock _clock = new();

    [Fact]
    public async Task Saves_order_and_publishes_OrderPlaced()
    {
        var handler = new PlaceOrderHandler(_repository, _publisher, _clock);

        var orderId = await handler.HandleAsync(
            new PlaceOrderCommand("customer-1", new[] { new OrderLineDto("p1", 2, 10m) }),
            CancellationToken.None);

        Assert.True(_repository.Orders.ContainsKey(orderId));
        var evt = Assert.IsType<OrderPlacedIntegrationEvent>(Assert.Single(_publisher.Published));
        Assert.Equal(orderId, evt.OrderId);
        Assert.Equal(20m, evt.Total);
        Assert.Equal("OrderPlaced", evt.EventType);
        var line = Assert.Single(evt.Lines); // the Inventory service reserves stock from these
        Assert.Equal("p1", line.ProductId);
        Assert.Equal(2, line.Quantity);
    }

    [Fact]
    public async Task Invalid_order_is_not_saved_or_published()
    {
        var handler = new PlaceOrderHandler(_repository, _publisher, _clock);

        await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(
            new PlaceOrderCommand("customer-1", Array.Empty<OrderLineDto>()), CancellationToken.None));

        Assert.Empty(_repository.Orders);
        Assert.Empty(_publisher.Published);
    }
}
