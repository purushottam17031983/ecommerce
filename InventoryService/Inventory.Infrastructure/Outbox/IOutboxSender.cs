namespace Inventory.Infrastructure.Outbox;

/// <summary>
/// Sends one stored outbox message to the outside world. Only the OutboxDispatcher uses it.
/// ServiceBusEventPublisher sends to Azure; LoggingEventPublisher just logs when no Service Bus is configured.
/// </summary>
public interface IOutboxSender
{
    Task SendAsync(OutboxMessage message, CancellationToken cancellationToken);
}
