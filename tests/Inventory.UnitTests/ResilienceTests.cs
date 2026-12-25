using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Inventory.Application.Abstractions;
using Inventory.Domain.Common;
using Inventory.Infrastructure.Messaging;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Resilience;
using Polly.CircuitBreaker;
using Polly.Registry;

namespace Inventory.UnitTests;

public sealed class ResilienceTests
{
    private static readonly SqliteException DatabaseBusy = new("database is locked", 5);

    [Fact]
    public async Task Save_retry_recovers_when_sqlite_is_busy_for_a_moment()
    {
        var inner = new FlakyUnitOfWork(failuresBeforeSuccess: 2);
        var unitOfWork = new ResilientUnitOfWork(inner, Pipelines());

        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.Equal(3, inner.Calls); // 2 failures + 1 success
    }

    [Fact]
    public async Task Concurrency_conflict_is_not_retried_by_the_database_pipeline()
    {
        var inner = new FlakyUnitOfWork(failuresBeforeSuccess: 5, error: new DbUpdateConcurrencyException("changed"));
        var unitOfWork = new ResilientUnitOfWork(inner, Pipelines());

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => unitOfWork.SaveChangesAsync(CancellationToken.None));
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task Database_circuit_opens_after_repeated_failures_and_then_fails_fast()
    {
        var inner = new FlakyUnitOfWork(failuresBeforeSuccess: int.MaxValue);
        var unitOfWork = new ResilientUnitOfWork(inner, Pipelines(o =>
        {
            o.Database.MaxRetryAttempts = 1;
            o.Database.MinimumThroughput = 2;
        }));

        await Assert.ThrowsAsync<SqliteException>(() => unitOfWork.SaveChangesAsync(CancellationToken.None));
        var callsBefore = inner.Calls;

        await Assert.ThrowsAsync<BrokenCircuitException>(() => unitOfWork.SaveChangesAsync(CancellationToken.None));
        Assert.Equal(callsBefore, inner.Calls); // the database was not even called
    }

    [Theory]
    [InlineData(1, MessageFailureAction.Abandon)]
    [InlineData(4, MessageFailureAction.Abandon)]
    [InlineData(5, MessageFailureAction.DeadLetter)]
    public void Transient_message_failures_are_retried_until_max_delivery_attempts(int deliveryCount, MessageFailureAction expected)
    {
        var decision = MessageFailurePolicy.Decide(new TimeoutException(), deliveryCount, maxDeliveryAttempts: 5);
        Assert.Equal(expected, decision.Action);
    }

    [Fact]
    public void Broken_business_rule_is_dead_lettered_at_once()
    {
        var decision = MessageFailurePolicy.Decide(new DomainException("quantity must be positive"), deliveryCount: 1, maxDeliveryAttempts: 5);
        Assert.Equal(MessageFailureAction.DeadLetter, decision.Action);
        Assert.Equal("BusinessRuleViolation", decision.DeadLetterReason);
    }

    [Fact]
    public void Open_circuit_pauses_the_consumer()
    {
        var decision = MessageFailurePolicy.Decide(new BrokenCircuitException(), deliveryCount: 1, maxDeliveryAttempts: 5);
        Assert.Equal(MessageFailureAction.PauseAndAbandon, decision.Action);
    }

    [Fact]
    public void Replayed_message_for_another_subscription_is_skipped()
    {
        var properties = new Dictionary<string, object> { [ReplayRouting.ReplayTargetProperty] = "other-service" };

        Assert.True(ReplayRouting.IsForAnotherSubscription(properties, "inventory-service"));
        Assert.False(ReplayRouting.IsForAnotherSubscription(properties, "other-service"));
        Assert.False(ReplayRouting.IsForAnotherSubscription(new Dictionary<string, object>(), "inventory-service"));
    }

    /// <summary>The real pipelines, with zero waits so the tests run instantly.</summary>
    private static ResiliencePipelineProvider<string> Pipelines(Action<ResilienceOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<ResilienceOptions>(o =>
        {
            o.Database.BaseDelay = TimeSpan.Zero;
            o.Publishing.BaseDelay = TimeSpan.Zero;
            o.MessageHandling.BaseDelay = TimeSpan.Zero;
            configure?.Invoke(o);
        });
        services.AddResiliencePipelines();
        return services.BuildServiceProvider().GetRequiredService<ResiliencePipelineProvider<string>>();
    }

    private sealed class FlakyUnitOfWork(int failuresBeforeSuccess, Exception? error = null) : IUnitOfWork
    {
        public int Calls { get; private set; }

        public Task SaveChangesAsync(CancellationToken ct)
        {
            Calls++;
            return Calls <= failuresBeforeSuccess ? Task.FromException(error ?? DatabaseBusy) : Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Message_pipeline_retries_the_whole_use_case_after_a_concurrency_conflict()
    {
        var pipeline = Pipelines().GetPipeline(ResiliencePipelines.MessageHandling);
        var attempts = 0;

        var result = await pipeline.ExecuteAsync(ct =>
        {
            attempts++;
            if (attempts == 1)
                throw new DbUpdateConcurrencyException("stock changed");
            return ValueTask.FromResult("reserved");
        }, CancellationToken.None);

        Assert.Equal("reserved", result);
        Assert.Equal(2, attempts);
    }
}
