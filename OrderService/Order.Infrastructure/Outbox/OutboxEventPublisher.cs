using Order.Application.Abstractions;
using Order.Application.IntegrationEvents;
using Order.Infrastructure.Persistence;
using Order.Infrastructure.Observability;

namespace Order.Infrastructure.Outbox;

/// <summary>
/// The IEventPublisher the Application gets. It does NOT talk to Service Bus: it only adds an OutboxMessage
/// to the same DbContext the repository uses. The next SaveChanges (the repository's) stores the business
/// data (here: the order) and the event in one SQLite transaction. That is the whole trick of the Outbox pattern.
/// </summary>
public sealed class OutboxEventPublisher : IEventPublisher
{
    private readonly OrderDbContext _db;

    public OutboxEventPublisher(OrderDbContext db) => _db = db;

    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        _db.Set<OutboxMessage>().Add(OutboxMessage.From(integrationEvent, CorrelationContext.Current));
        return Task.CompletedTask;
    }
}
