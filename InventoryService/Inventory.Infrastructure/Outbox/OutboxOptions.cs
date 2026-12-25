namespace Inventory.Infrastructure.Outbox;

/// <summary>Bound from the "Outbox" section of configuration.</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>How often the dispatcher looks for unsent messages.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Most messages sent per poll.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>
    /// Failed sends (each already retried by the Polly publishing pipeline) before a message is left alone.
    /// Such messages stay in the table; see GET /admin/outbox and POST /admin/outbox/retry-failed.
    /// </summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>Sent messages are deleted after this long. They are only kept to help you debug.</summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(7);
}
