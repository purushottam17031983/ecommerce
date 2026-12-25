using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Order.Application.Abstractions;
using Order.Application.IntegrationEvents;
using Order.Infrastructure.Outbox;
using Order.Infrastructure.Persistence;
using Order.Infrastructure.Resilience;
using Order.UnitTests.Fakes;
using Order.Application.Orders;

namespace Order.UnitTests;

/// <summary>Outbox pattern against a real (in-memory) SQLite database.</summary>
public sealed class OutboxTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<OrderDbContext> _options;

    public OutboxTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<OrderDbContext>().UseSqlite(_connection).Options;
        using var db = new OrderDbContext(_options);
        db.Database.Migrate();
    }

    [Fact]
    public async Task Placing_an_order_stores_the_order_and_its_event_in_one_save()
    {
        Guid orderId;
        await using (var db = new OrderDbContext(_options))
        {
            var handler = new PlaceOrderHandler(new SqliteOrderRepository(db), new OutboxEventPublisher(db), new FixedClock());
            orderId = await handler.HandleAsync(
                new PlaceOrderCommand("customer-1", new[] { new OrderLineDto("pen", 2, 1.5m) }), CancellationToken.None);
        }

        await using var check = new OrderDbContext(_options);
        Assert.Single(check.Orders);
        var message = Assert.Single(check.OutboxMessages);
        Assert.Equal("OrderPlaced", message.EventType);
        Assert.Contains(orderId.ToString(), message.Content);
        Assert.Null(message.ProcessedOnUtc); // waiting for the dispatcher
    }

    [Fact]
    public async Task Queued_event_is_not_stored_until_the_business_data_is_saved()
    {
        await using (var db = new OrderDbContext(_options))
            await new OutboxEventPublisher(db).PublishAsync(NewEvent(), CancellationToken.None); // no SaveChanges

        await using var check = new OrderDbContext(_options);
        Assert.Empty(check.OutboxMessages);
    }

    [Fact]
    public async Task Dispatcher_sends_pending_messages_and_marks_them_sent()
    {
        var evt = NewEvent();
        await Store(evt);
        var sender = new RecordingSender();

        var sent = await Dispatcher(sender).DispatchPendingAsync(CancellationToken.None);

        Assert.Equal(1, sent);
        Assert.Equal(evt.EventId, Assert.Single(sender.Sent).Id);
        await using var db = new OrderDbContext(_options);
        Assert.NotNull(Assert.Single(db.OutboxMessages).ProcessedOnUtc);
        Assert.Equal(0, await Dispatcher(sender).DispatchPendingAsync(CancellationToken.None)); // nothing left
    }

    [Fact]
    public async Task Failed_send_is_recorded_and_newer_messages_wait_to_keep_the_order()
    {
        var older = NewEvent(minutesAgo: 2);
        var newer = NewEvent(minutesAgo: 1);
        await Store(older, newer);
        var sender = new RecordingSender { FailuresLeft = 1 };

        Assert.Equal(0, await Dispatcher(sender).DispatchPendingAsync(CancellationToken.None));

        await using (var db = new OrderDbContext(_options))
        {
            var failed = await db.OutboxMessages.SingleAsync(m => m.Id == older.EventId);
            Assert.Equal(1, failed.Attempts);
            Assert.Contains("Service Bus down", failed.LastError);
            Assert.Null(failed.ProcessedOnUtc);
        }
        Assert.Empty(sender.Sent); // the newer one was not sent before the older one

        Assert.Equal(2, await Dispatcher(sender).DispatchPendingAsync(CancellationToken.None));
        Assert.Equal(new[] { older.EventId, newer.EventId }, sender.Sent.Select(m => m.Id));
    }

    [Fact]
    public async Task Message_that_keeps_failing_is_given_up_shown_by_the_monitor_and_can_be_retried()
    {
        await Store(NewEvent());
        var sender = new RecordingSender { FailuresLeft = int.MaxValue };
        var dispatcher = Dispatcher(sender, maxAttempts: 2);

        await dispatcher.DispatchPendingAsync(CancellationToken.None);
        await dispatcher.DispatchPendingAsync(CancellationToken.None);
        await dispatcher.DispatchPendingAsync(CancellationToken.None); // ignored now: 2 attempts used
        Assert.Equal(2, sender.Calls);

        await using var db = new OrderDbContext(_options);
        var monitor = new OutboxMonitor(db, Microsoft.Extensions.Options.Options.Create(new OutboxOptions { MaxAttempts = 2 }));
        var status = await monitor.GetStatusAsync(CancellationToken.None);
        Assert.Equal(0, status.Pending);
        Assert.Equal(1, status.Failed);

        Assert.Equal(1, await monitor.RetryFailedAsync(CancellationToken.None));
        sender.FailuresLeft = 0;
        Assert.Equal(1, await dispatcher.DispatchPendingAsync(CancellationToken.None));
    }

    public void Dispose() => _connection.Dispose();

    private static TestEvent NewEvent(int minutesAgo = 0) =>
        new(Guid.NewGuid(), new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc).AddMinutes(-minutesAgo));

    private async Task Store(params IIntegrationEvent[] events)
    {
        await using var db = new OrderDbContext(_options);
        foreach (var e in events)
            db.OutboxMessages.Add(OutboxMessage.From(e));
        await db.SaveChangesAsync();
    }

    private OutboxDispatcher Dispatcher(IOutboxSender sender, int maxAttempts = 10)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<OrderDbContext>(o => o.UseSqlite(_connection));
        services.Configure<ResilienceOptions>(o => o.Database.BaseDelay = TimeSpan.Zero);
        services.AddResiliencePipelines();
        services.Configure<OutboxOptions>(o => o.MaxAttempts = maxAttempts);
        services.AddSingleton(sender);
        services.AddSingleton<IClock>(new FixedClock());
        return ActivatorUtilities.CreateInstance<OutboxDispatcher>(services.BuildServiceProvider());
    }

    private sealed record TestEvent(Guid EventId, DateTime OccurredOnUtc) : IIntegrationEvent
    {
        public string EventType => "TestEvent";
    }

    private sealed class RecordingSender : IOutboxSender
    {
        public List<OutboxMessage> Sent { get; } = new();
        public int FailuresLeft { get; set; }
        public int Calls { get; private set; }

        public Task SendAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Calls++;
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("Service Bus down");
            }
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}
