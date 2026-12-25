using Payment.Application.Abstractions;
using Payment.Application.IntegrationEvents;
using Payment.Infrastructure.Persistence;
using Payment.Infrastructure.Observability;

namespace Payment.Infrastructure.Outbox;

/// <summary>
/// The IEventPublisher the Application gets. It does NOT talk to Service Bus: it only adds an OutboxMessage
/// to the same DbContext the repository uses. The next SaveChanges (the repository's) stores the business
/// data (here: the payment) and the event in one SQLite transaction. That is the whole trick of the Outbox pattern.
/// </summary>
public sealed class OutboxEventPublisher : IEventPublisher
{
    private readonly PaymentDbContext _db;

    public OutboxEventPublisher(PaymentDbContext db) => _db = db;

    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        _db.Set<OutboxMessage>().Add(OutboxMessage.From(integrationEvent, CorrelationContext.Current));
        return Task.CompletedTask;
    }
}
