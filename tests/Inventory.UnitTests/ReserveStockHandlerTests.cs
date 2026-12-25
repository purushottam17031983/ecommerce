using Inventory.Application.IntegrationEvents;
using Inventory.Application.Reservations;
using Inventory.Domain.Products;
using Inventory.Domain.Reservations;
using Inventory.UnitTests.Fakes;

namespace Inventory.UnitTests;

public class ReserveStockHandlerTests
{
    private readonly FakeProductRepository _products = new();
    private readonly FakeStockReservationRepository _reservations = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeEventPublisher _publisher = new();
    private readonly FixedClock _clock = new();

    public ReserveStockHandlerTests()
    {
        _products.Add(Product.Create("book-ddd", "DDD book", 2));
        _products.Add(Product.Create("pen", "Blue pen", 10));
    }

    private ReserveStockHandler NewHandler() => new(_products, _reservations, _unitOfWork, _publisher, _clock);

    [Fact]
    public async Task Stock_available_is_reserved_saved_and_publishes_StockReserved()
    {
        var orderId = Guid.NewGuid();

        var result = await NewHandler().HandleAsync(
            new ReserveStockCommand(orderId, [new("book-ddd", 1), new("pen", 3)]), CancellationToken.None);

        Assert.Equal(ReservationStatus.Reserved, result.Status);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Equal(7, _products.Products["pen"].QuantityAvailable);
        var evt = Assert.IsType<StockReservedIntegrationEvent>(Assert.Single(_publisher.Published));
        Assert.Equal(orderId, evt.OrderId);
        Assert.Equal(result.ReservationId, evt.ReservationId);
        Assert.Equal("StockReserved", evt.EventType);
    }

    [Fact]
    public async Task Not_enough_stock_is_saved_as_rejected_and_publishes_StockReservationFailed()
    {
        var result = await NewHandler().HandleAsync(
            new ReserveStockCommand(Guid.NewGuid(), [new("book-ddd", 5)]), CancellationToken.None);

        Assert.Equal(ReservationStatus.Rejected, result.Status);
        Assert.Single(_reservations.Reservations);
        Assert.Equal(0, _products.Products["book-ddd"].QuantityReserved);
        var evt = Assert.IsType<StockReservationFailedIntegrationEvent>(Assert.Single(_publisher.Published));
        Assert.Contains("Not enough stock", evt.Reason);
    }

    [Fact]
    public async Task Duplicate_OrderPlaced_does_not_reserve_twice_but_publishes_the_outcome_again()
    {
        var command = new ReserveStockCommand(Guid.NewGuid(), [new ReservationLineDto("pen", 4)]);
        var handler = NewHandler();

        var first = await handler.HandleAsync(command, CancellationToken.None);
        var second = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(first.ReservationId, second.ReservationId);
        Assert.Single(_reservations.Reservations);
        Assert.Equal(4, _products.Products["pen"].QuantityReserved);
        Assert.Equal(2, _publisher.Published.Count);
        Assert.All(_publisher.Published, e => Assert.IsType<StockReservedIntegrationEvent>(e));
    }
}
