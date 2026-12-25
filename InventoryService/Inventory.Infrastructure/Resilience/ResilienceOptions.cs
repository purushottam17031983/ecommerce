namespace Inventory.Infrastructure.Resilience;

/// <summary>
/// Bound from the "Resilience" section of configuration.
/// One block per pipeline, so publishing, database calls and message handling can be tuned separately.
/// </summary>
public sealed class ResilienceOptions
{
    public const string SectionName = "Resilience";

    /// <summary>Sending events to Service Bus.</summary>
    public PipelineSettings Publishing { get; set; } = new()
    {
        MaxRetryAttempts = 3,
        BaseDelay = TimeSpan.FromMilliseconds(500),
        AttemptTimeout = TimeSpan.FromSeconds(10)
    };

    /// <summary>Reading and writing the SQLite database.</summary>
    public PipelineSettings Database { get; set; } = new()
    {
        MaxRetryAttempts = 3,
        BaseDelay = TimeSpan.FromMilliseconds(200)
    };

    /// <summary>Running the whole use case for one received message.</summary>
    public PipelineSettings MessageHandling { get; set; } = new()
    {
        MaxRetryAttempts = 2,
        BaseDelay = TimeSpan.FromSeconds(1)
    };

    /// <summary>
    /// How many times Service Bus may deliver a message before this service dead-letters it itself,
    /// with the real error as the reason. Keep it below the subscription's MaxDeliveryCount (default 10),
    /// which stays as the broker's safety net.
    /// </summary>
    public int MaxDeliveryAttempts { get; set; } = 5;
}

/// <summary>Retry + circuit breaker (+ optional timeout) settings for one pipeline.</summary>
public sealed class PipelineSettings
{
    /// <summary>Retries after the first try (so 3 means up to 4 tries). Polly needs at least 1.</summary>
    public int MaxRetryAttempts { get; set; } = 3;

    /// <summary>First wait. Exponential backoff doubles it each retry: 200ms, 400ms, 800ms...</summary>
    public TimeSpan BaseDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Adds randomness to each wait so many callers do not retry at the same moment.</summary>
    public bool UseJitter { get; set; } = true;

    /// <summary>Open the circuit when at least this share of calls fail (0.5 = 50%)...</summary>
    public double FailureRatio { get; set; } = 0.5;

    /// <summary>...within this window...</summary>
    public TimeSpan SamplingDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>...and there were at least this many calls (so 1 failure out of 1 does not open it).</summary>
    public int MinimumThroughput { get; set; } = 10;

    /// <summary>How long the circuit stays open (calls fail fast) before one trial call is let through.</summary>
    public TimeSpan BreakDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Optional time limit for each single try. Empty means no timeout strategy.</summary>
    public TimeSpan? AttemptTimeout { get; set; }
}
