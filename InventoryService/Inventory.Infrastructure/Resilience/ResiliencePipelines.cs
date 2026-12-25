using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace Inventory.Infrastructure.Resilience;

/// <summary>
/// Registers the named Polly pipelines. Classes ask for one by name through
/// ResiliencePipelineProvider&lt;string&gt; and run their call inside it.
///
/// Order of strategies matters. Each pipeline is: Retry (outer) -> Circuit breaker -> Timeout (inner).
/// So every single try is timed, every try is counted by the breaker, and the retry
/// stops at once when the breaker is open (BrokenCircuitException is not retried).
/// </summary>
public static class ResiliencePipelines
{
    public const string Publishing = "inventory-servicebus-publishing";
    public const string Database = "inventory-database";
    public const string MessageHandling = "inventory-message-handling";

    public static IServiceCollection AddResiliencePipelines(this IServiceCollection services)
    {
        services.AddResiliencePipeline(Publishing, (builder, context) =>
            Build(builder, Settings(context.ServiceProvider).Publishing,
                retryWhen: TransientErrors.IsTransientServiceBus,
                breakWhen: TransientErrors.IsTransientServiceBus));

        services.AddResiliencePipeline(Database, (builder, context) =>
            Build(builder, Settings(context.ServiceProvider).Database,
                retryWhen: TransientErrors.IsTransientDatabase,
                breakWhen: TransientErrors.IsTransientDatabase));

        services.AddResiliencePipeline(MessageHandling, (builder, context) =>
            Build(builder, Settings(context.ServiceProvider).MessageHandling,
                retryWhen: TransientErrors.ShouldRetryMessage,
                breakWhen: TransientErrors.IsMessageHandlingFailure));

        return services;
    }

    private static ResilienceOptions Settings(IServiceProvider services) =>
        services.GetRequiredService<IOptions<ResilienceOptions>>().Value;

    private static void Build(
        ResiliencePipelineBuilder builder,
        PipelineSettings settings,
        Func<Exception, bool> retryWhen,
        Func<Exception, bool> breakWhen)
    {
        builder.AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle(retryWhen),
            MaxRetryAttempts = settings.MaxRetryAttempts,
            Delay = settings.BaseDelay,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = settings.UseJitter
        });

        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle(breakWhen),
            FailureRatio = settings.FailureRatio,
            SamplingDuration = settings.SamplingDuration,
            MinimumThroughput = settings.MinimumThroughput,
            BreakDuration = settings.BreakDuration
        });

        if (settings.AttemptTimeout is { } timeout)
            builder.AddTimeout(timeout);
    }
}
