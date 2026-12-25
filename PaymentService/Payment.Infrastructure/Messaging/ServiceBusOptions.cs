namespace Payment.Infrastructure.Messaging;

/// <summary>Bound from the "ServiceBus" section of configuration.</summary>
public sealed class ServiceBusOptions
{
    public const string SectionName = "ServiceBus";

    /// <summary>
    /// Keep this out of source control: use user-secrets locally and
    /// app settings / Key Vault in Azure. Empty means "run without Service Bus".
    /// </summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Topic the Order service publishes OrderPlaced to.</summary>
    public string OrderEventsTopic { get; set; } = "order-events";

    /// <summary>This service's subscription on the order topic.</summary>
    public string OrderEventsSubscription { get; set; } = "payment-service";

    /// <summary>Topic this service publishes PaymentCompleted to.</summary>
    public string PaymentEventsTopic { get; set; } = "payment-events";

    public int MaxConcurrentCalls { get; set; } = 4;
}
