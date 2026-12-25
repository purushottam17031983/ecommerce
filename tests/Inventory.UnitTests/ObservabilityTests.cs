using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Inventory.Application.IntegrationEvents;
using Inventory.Infrastructure.Observability;
using Inventory.Infrastructure.Outbox;
using Inventory.Infrastructure.Persistence;

namespace Inventory.UnitTests;

/// <summary>Correlation ids, log helpers and the outbox health check.</summary>
public sealed class ObservabilityTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<InventoryDbContext> _options;

    public ObservabilityTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(_connection).Options;
        using var db = new InventoryDbContext(_options);
        db.Database.Migrate();
    }

    private sealed record TestEvent(Guid EventId, DateTime OccurredOnUtc, Guid OrderId) : IIntegrationEvent
    {
        public string EventType => "TestEvent";
    }

    private static TestEvent NewEvent() => new(Guid.NewGuid(), new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc), Guid.NewGuid());

    [Theory]
    [InlineData("abc-123")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e")]
    public void Sanitize_accepts_plain_ids(string id) => Assert.Equal(id, CorrelationContext.Sanitize(id));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("line\nbreak")]
    public void Sanitize_rejects_unsafe_ids(string? id) => Assert.Null(CorrelationContext.Sanitize(id));

    [Fact]
    public void Sanitize_rejects_ids_longer_than_64() =>
        Assert.Null(CorrelationContext.Sanitize(new string('a', CorrelationContext.MaxLength + 1)));

    [Fact]
    public void Begin_sets_the_id_and_dispose_restores_the_previous_one()
    {
        using (CorrelationContext.Begin("outer"))
        {
            using (CorrelationContext.Begin("inner"))
                Assert.Equal("inner", CorrelationContext.Current);
            Assert.Equal("outer", CorrelationContext.Current);
        }
        Assert.Null(CorrelationContext.Current);
    }

    [Fact]
    public async Task Outbox_row_stores_the_current_correlation_id()
    {
        var evt = NewEvent();
        await using (var db = new InventoryDbContext(_options))
        {
            using (CorrelationContext.Begin("corr-42"))
                await new OutboxEventPublisher(db).PublishAsync(evt, CancellationToken.None);
            await db.SaveChangesAsync();
        }

        await using var check = new InventoryDbContext(_options);
        var row = Assert.Single(check.OutboxMessages);
        Assert.Equal("corr-42", row.CorrelationId);
    }

    [Fact]
    public void Order_id_is_read_from_any_event_json()
    {
        var evt = NewEvent();
        var message = OutboxMessage.From(evt);
        Assert.Equal(evt.OrderId, LogScopes.TryReadOrderId(message.Content));
        Assert.Null(LogScopes.TryReadOrderId("{\"other\":1}"));
        Assert.Null(LogScopes.TryReadOrderId("not json"));
    }

    [Fact]
    public async Task Outbox_health_is_healthy_when_nothing_is_stuck()
    {
        await using var db = new InventoryDbContext(_options);
        var result = await new OutboxHealthCheck(db, Options.Create(new OutboxOptions())).CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Outbox_health_is_degraded_when_a_message_gave_up()
    {
        await using (var db = new InventoryDbContext(_options))
        {
            var message = OutboxMessage.From(NewEvent());
            message.MarkFailed("boom");
            db.OutboxMessages.Add(message);
            await db.SaveChangesAsync();
        }

        await using var check = new InventoryDbContext(_options);
        var options = Options.Create(new OutboxOptions { MaxAttempts = 1 });
        var result = await new OutboxHealthCheck(check, options).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Equal(1, result.Data["failed"]);
    }

    public void Dispose() => _connection.Dispose();
}
