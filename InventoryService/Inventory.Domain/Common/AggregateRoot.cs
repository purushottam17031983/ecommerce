namespace Inventory.Domain.Common;

/// <summary>
/// Base class for aggregate roots. It collects domain events raised by business methods
/// so the application layer can publish them after the aggregate has been saved.
/// </summary>
public abstract class AggregateRoot
{
    private readonly List<IDomainEvent> _domainEvents = new();

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}
