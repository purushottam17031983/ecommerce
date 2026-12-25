using Inventory.Application.Abstractions;
using Inventory.Application.IntegrationEvents;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Observability;

namespace Inventory.Infrastructure.Outbox;

/// <summary>
/// The IEventPublisher the Application gets. It does NOT talk to Service Bus: it only adds an OutboxMessage
/// to the same DbContext the repository uses. The next SaveChanges (the repository's) stores the business
/// data (here: the reservation and the stock levels) and the event in one SQLite transaction. That is the whole trick of the Outbox pattern.
/// </summary>
public sealed class OutboxEventPublisher : IEventPublisher
{
    private readonly InventoryDbContext _db;

    public OutboxEventPublisher(InventoryDbContext db) => _db = db;

    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        _db.Set<OutboxMessage>().Add(OutboxMessage.From(integrationEvent, CorrelationContext.Current));
        return Task.CompletedTask;
    }
}
