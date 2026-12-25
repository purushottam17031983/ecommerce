namespace Inventory.Domain.Common;

/// <summary>
/// Something that happened inside the domain that other parts of the system may care about.
/// Domain events are plain objects: they know nothing about Service Bus, JSON or HTTP.
/// </summary>
public interface IDomainEvent
{
    Guid EventId { get; }
    DateTime OccurredOnUtc { get; }
}
