using Microsoft.Extensions.Logging;
using Inventory.Infrastructure.Outbox;

namespace Inventory.Infrastructure.Messaging;

/// <summary>
/// Fallback used when no Service Bus connection string is configured.
/// The outbox still works the same way; this sender only logs each message instead of sending it.
/// </summary>
public sealed class LoggingEventPublisher : IOutboxSender
{
    private readonly ILogger<LoggingEventPublisher> _logger;

    public LoggingEventPublisher(ILogger<LoggingEventPublisher> logger) => _logger = logger;

    public Task SendAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        _logger.LogWarning("Service Bus is not configured. Would publish {EventType} {EventId}: {Content}",
            message.EventType, message.Id, message.Content);
        return Task.CompletedTask;
    }
}
