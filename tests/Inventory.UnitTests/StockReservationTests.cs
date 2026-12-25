using Inventory.Domain.Common;
using Inventory.Domain.Products;
using Inventory.Domain.Reservations;
using Inventory.Domain.Reservations.Events;

namespace Inventory.UnitTests;

public class StockReservationTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

    private readonly Product _book = Product.Create("book-ddd", "DDD book", 2);
    private readonly Product _pen = Product.Create("pen", "Blue pen", 10);

    private IReadOnlyDictionary<string, Product> Stock() =>
        new Dictionary<string, Product> { [_book.Id] = _book, [_pen.Id] = _pen };

    [Fact]
    public void All_lines_in_stock_are_reserved()
    {
        var orderId = Guid.NewGuid();

        var reservation = StockReservation.Create(orderId,
            [new ReservationLine("book-ddd", 1), new ReservationLine("pen", 3)], Stock(), Now);

        Assert.Equal(ReservationStatus.Reserved, reservation.Status);
        Assert.Equal(1, _book.QuantityReserved);
        Assert.Equal(3, _pen.QuantityReserved);
        var reserved = Assert.Single(reservation.DomainEvents.OfType<StockReserved>());
        Assert.Equal(orderId, reserved.OrderId);
        Assert.Equal(2, reserved.Lines.Count);
    }

    [Fact]
    public void One_line_short_of_stock_rejects_the_whole_order_and_reserves_nothing()
    {
        var reservation = StockReservation.Create(Guid.NewGuid(),
            [new ReservationLine("pen", 3), new ReservationLine("book-ddd", 5)], Stock(), Now);

        Assert.Equal(ReservationStatus.Rejected, reservation.Status);
        Assert.Contains("book-ddd", reservation.FailureReason);
        Assert.Equal(0, _pen.QuantityReserved); // all or nothing
        Assert.Equal(0, _book.QuantityReserved);
        Assert.Single(reservation.DomainEvents.OfType<StockReservationFailed>());
    }

    [Fact]
    public void Unknown_product_is_rejected()
    {
        var reservation = StockReservation.Create(Guid.NewGuid(), [new ReservationLine("mug", 1)], Stock(), Now);

        Assert.Equal(ReservationStatus.Rejected, reservation.Status);
        Assert.Equal("Unknown product 'mug'.", reservation.FailureReason);
    }

    [Fact]
    public void Order_without_lines_is_rejected()
    {
        var reservation = StockReservation.Create(Guid.NewGuid(), [], Stock(), Now);

        Assert.Equal(ReservationStatus.Rejected, reservation.Status);
        Assert.Equal("The order has no lines to reserve.", reservation.FailureReason);
    }

    [Fact]
    public void Same_product_on_two_lines_is_reserved_as_one()
    {
        // 1 + 1 = 2 books, exactly what is in stock.
        var reservation = StockReservation.Create(Guid.NewGuid(),
            [new ReservationLine("book-ddd", 1), new ReservationLine("book-ddd", 1)], Stock(), Now);

        Assert.Equal(ReservationStatus.Reserved, reservation.Status);
        var line = Assert.Single(reservation.Lines);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(0, _book.QuantityAvailable);
    }

    [Fact]
    public void Zero_quantity_line_breaks_a_business_rule()
    {
        Assert.Throws<DomainException>(() => new ReservationLine("pen", 0));
    }
}
