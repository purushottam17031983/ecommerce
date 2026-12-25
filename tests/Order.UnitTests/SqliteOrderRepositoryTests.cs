using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Order.Domain.Orders;
using Order.Infrastructure.Persistence;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.UnitTests;

/// <summary>
/// Checks the EF Core mapping against a real SQLite database that lives in memory
/// for the duration of each test.
/// </summary>
public sealed class SqliteOrderRepositoryTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<OrderDbContext> _options;

    public SqliteOrderRepositoryTests()
    {
        _connection.Open(); // the in-memory database exists only while this connection is open
        _options = new DbContextOptionsBuilder<OrderDbContext>().UseSqlite(_connection).Options;
        using var db = new OrderDbContext(_options);
        db.Database.Migrate();
    }

    [Fact]
    public async Task Saves_and_loads_order_with_lines_and_payment()
    {
        var order = OrderEntity.Place("customer-1", new[] { new OrderLine("p1", 2, 10.25m), new OrderLine("p2", 1, 5m) }, Now);

        await using (var db = new OrderDbContext(_options))
            await new SqliteOrderRepository(db).AddAsync(order, CancellationToken.None);

        // A new DbContext proves the data really comes from the database.
        await using (var db = new OrderDbContext(_options))
        {
            var repository = new SqliteOrderRepository(db);
            var loaded = await repository.GetByIdAsync(order.Id, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.Equal(2, loaded!.Lines.Count);
            Assert.Equal(25.5m, loaded.Total);

            loaded.MarkAsPaid("pay-1", 25.5m, Now);
            await repository.UpdateAsync(loaded, CancellationToken.None);
            Assert.Equal(DateTimeKind.Utc, loaded.CreatedAtUtc.Kind);
        }

        await using (var db = new OrderDbContext(_options))
        {
            var reloaded = await new SqliteOrderRepository(db).GetByIdAsync(order.Id, CancellationToken.None);
            Assert.Equal(OrderStatus.Paid, reloaded!.Status);
            Assert.Equal("pay-1", reloaded.PaymentId);
        }
    }

    public void Dispose() => _connection.Dispose();
}
