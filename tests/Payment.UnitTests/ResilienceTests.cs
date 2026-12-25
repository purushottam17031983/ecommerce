using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application.Abstractions;
using Payment.Domain.Common;
using Payment.Infrastructure.Messaging;
using Payment.Infrastructure.Persistence;
using Payment.Infrastructure.Resilience;
using Polly.CircuitBreaker;
using Polly.Registry;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.UnitTests;

public sealed class ResilienceTests
{
    private static readonly SqliteException DatabaseBusy = new("database is locked", 5);

    [Fact]
    public async Task Database_retry_recovers_when_sqlite_is_busy_for_a_moment()
    {
        var inner = new FlakyPaymentRepository(failuresBeforeSuccess: 2);
        var repository = new ResilientPaymentRepository(inner, Pipelines());

        await repository.AddAsync(NewPayment(), CancellationToken.None);

        Assert.Equal(3, inner.Calls); // 2 failures + 1 success
    }

    [Fact]
    public async Task Database_errors_that_are_not_transient_are_not_retried()
    {
        var inner = new FlakyPaymentRepository(failuresBeforeSuccess: 5, error: new DbUpdateConcurrencyException("changed"));
        var repository = new ResilientPaymentRepository(inner, Pipelines());

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.AddAsync(NewPayment(), CancellationToken.None));
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task Database_circuit_opens_after_repeated_failures_and_then_fails_fast()
    {
        var inner = new FlakyPaymentRepository(failuresBeforeSuccess: int.MaxValue);
        var repository = new ResilientPaymentRepository(inner, Pipelines(o =>
        {
            o.Database.MaxRetryAttempts = 1;
            o.Database.MinimumThroughput = 2;
        }));

        await Assert.ThrowsAsync<SqliteException>(() => repository.AddAsync(NewPayment(), CancellationToken.None));
        var callsBefore = inner.Calls;

        await Assert.ThrowsAsync<BrokenCircuitException>(() => repository.AddAsync(NewPayment(), CancellationToken.None));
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
        var decision = MessageFailurePolicy.Decide(new DomainException("negative total"), deliveryCount: 1, maxDeliveryAttempts: 5);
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

        Assert.True(ReplayRouting.IsForAnotherSubscription(properties, "payment-service"));
        Assert.False(ReplayRouting.IsForAnotherSubscription(properties, "other-service"));
        Assert.False(ReplayRouting.IsForAnotherSubscription(new Dictionary<string, object>(), "payment-service"));
    }

    private static PaymentEntity NewPayment() =>
        PaymentEntity.Start(Guid.NewGuid(), "customer-1", 10m, DateTime.UtcNow);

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

    private sealed class FlakyPaymentRepository(int failuresBeforeSuccess, Exception? error = null) : IPaymentRepository
    {
        public int Calls { get; private set; }

        private Task Next()
        {
            Calls++;
            return Calls <= failuresBeforeSuccess ? Task.FromException(error ?? DatabaseBusy) : Task.CompletedTask;
        }

        public async Task<PaymentEntity?> GetByIdAsync(Guid id, CancellationToken ct) { await Next(); return null; }
        public async Task<PaymentEntity?> GetByOrderIdAsync(Guid orderId, CancellationToken ct) { await Next(); return null; }
        public Task AddAsync(PaymentEntity payment, CancellationToken ct) => Next();
        public Task UpdateAsync(PaymentEntity payment, CancellationToken ct) => Next();
    }
}
