using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Payment.Domain.Payments;
using Payment.Infrastructure.Persistence;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.UnitTests;

/// <summary>
/// Checks the EF Core mapping against a real SQLite database that lives in memory
/// for the duration of each test.
/// </summary>
public sealed class SqlitePaymentRepositoryTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<PaymentDbContext> _options;

    public SqlitePaymentRepositoryTests()
    {
        _connection.Open(); // the in-memory database exists only while this connection is open
        _options = new DbContextOptionsBuilder<PaymentDbContext>().UseSqlite(_connection).Options;
        using var db = new PaymentDbContext(_options);
        db.Database.Migrate();
    }

    [Fact]
    public async Task Saves_and_loads_payment_by_order()
    {
        var payment = PaymentEntity.Start(Guid.NewGuid(), "customer-1", 25.5m, Now);

        await using (var db = new PaymentDbContext(_options))
        {
            var repository = new SqlitePaymentRepository(db);
            await repository.AddAsync(payment, CancellationToken.None);
            payment.Complete("TX-1", Now);
            await repository.UpdateAsync(payment, CancellationToken.None);
        }

        // A new DbContext proves the data really comes from the database.
        await using (var db = new PaymentDbContext(_options))
        {
            var loaded = await new SqlitePaymentRepository(db).GetByOrderIdAsync(payment.OrderId, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.Equal(payment.Id, loaded!.Id);
            Assert.Equal(25.5m, loaded.Amount);
            Assert.Equal(PaymentStatus.Completed, loaded.Status);
            Assert.Equal("TX-1", loaded.TransactionReference);
            Assert.Equal(DateTimeKind.Utc, loaded.CreatedAtUtc.Kind);
        }
    }

    [Fact]
    public async Task Second_payment_for_same_order_is_rejected_by_unique_index()
    {
        var orderId = Guid.NewGuid();

        await using var db = new PaymentDbContext(_options);
        var repository = new SqlitePaymentRepository(db);
        await repository.AddAsync(PaymentEntity.Start(orderId, "customer-1", 10m, Now), CancellationToken.None);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            repository.AddAsync(PaymentEntity.Start(orderId, "customer-1", 10m, Now), CancellationToken.None));
    }

    public void Dispose() => _connection.Dispose();
}
