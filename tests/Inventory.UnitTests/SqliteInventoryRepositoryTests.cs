using Inventory.Domain.Products;
using Inventory.Domain.Reservations;
using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.UnitTests;

/// <summary>
/// Checks the EF Core mapping against a real SQLite database that lives in memory
/// for the duration of each test.
/// </summary>
public sealed class SqliteInventoryRepositoryTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<InventoryDbContext> _options;

    public SqliteInventoryRepositoryTests()
    {
        _connection.Open(); // the in-memory database exists only while this connection is open
        _options = new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(_connection).Options;
        using var db = new InventoryDbContext(_options);
        db.Database.Migrate();
    }

    [Fact]
    public async Task Migration_seeds_the_starter_products()
    {
        await using var db = new InventoryDbContext(_options);
        var products = await new SqliteProductRepository(db).ListAsync(CancellationToken.None);

        Assert.Contains(products, p => p.Id == "book-ddd" && p.QuantityOnHand == 10);
        Assert.Contains(products, p => p.Id == "pen");
    }

    [Fact]
    public async Task Reservation_and_product_stock_are_saved_together()
    {
        var orderId = Guid.NewGuid();

        await using (var db = new InventoryDbContext(_options))
        {
            var products = await new SqliteProductRepository(db).GetByIdsAsync(["book-ddd", "pen"], CancellationToken.None);
            var reservation = StockReservation.Create(orderId,
                [new ReservationLine("book-ddd", 2), new ReservationLine("pen", 5)], products, Now);
            new SqliteStockReservationRepository(db).Add(reservation);
            await db.SaveChangesAsync();
        }

        // A new DbContext proves the data really comes from the database.
        await using (var db = new InventoryDbContext(_options))
        {
            var loaded = await new SqliteStockReservationRepository(db).GetByOrderIdAsync(orderId, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.Equal(ReservationStatus.Reserved, loaded!.Status);
            Assert.Equal(2, loaded.Lines.Count);
            Assert.Equal(DateTimeKind.Utc, loaded.CreatedAtUtc.Kind);

            var book = await new SqliteProductRepository(db).GetByIdAsync("book-ddd", CancellationToken.None);
            Assert.Equal(2, book!.QuantityReserved);
            Assert.Equal(8, book.QuantityAvailable);
        }
    }

    [Fact]
    public async Task Second_reservation_for_same_order_is_rejected_by_unique_index()
    {
        var orderId = Guid.NewGuid();
        var none = new Dictionary<string, Product>();

        await using var db = new InventoryDbContext(_options);
        db.StockReservations.Add(StockReservation.Create(orderId, [], none, Now));
        await db.SaveChangesAsync();

        db.StockReservations.Add(StockReservation.Create(orderId, [], none, Now));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_contexts_reserving_the_same_product_at_once_cannot_both_win()
    {
        await using var first = new InventoryDbContext(_options);
        await using var second = new InventoryDbContext(_options);

        var pen1 = await first.Products.SingleAsync(p => p.Id == "pen");
        var pen2 = await second.Products.SingleAsync(p => p.Id == "pen");

        pen1.Reserve(60);
        pen2.Reserve(60); // each one thinks 100 are available
        await first.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    public void Dispose() => _connection.Dispose();
}
