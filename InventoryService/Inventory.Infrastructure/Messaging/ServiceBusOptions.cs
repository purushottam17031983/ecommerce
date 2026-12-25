namespace Inventory.Infrastructure.Messaging;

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
    public string OrderEventsSubscription { get; set; } = "inventory-service";

    /// <summary>Topic this service publishes StockReserved and StockReservationFailed to.</summary>
    public string InventoryEventsTopic { get; set; } = "inventory-events";

    public int MaxConcurrentCalls { get; set; } = 4;
}
