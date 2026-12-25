using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Inventory.Infrastructure.Outbox;
using Inventory.Infrastructure.Resilience;
using Polly;
using Polly.Registry;

namespace Inventory.Infrastructure.Messaging;

/// <summary>
/// Sends stored outbox messages to the "inventory-events" topic.
/// Same message format as the Order and Payment services, so every service reads the others' messages.
/// Only the OutboxDispatcher calls it. Each send runs inside the "publishing" Polly pipeline: retry with backoff, then a circuit breaker.
/// </summary>
public sealed class ServiceBusEventPublisher : IOutboxSender, IAsyncDisposable
{
    private readonly ServiceBusSender _sender;
    private readonly ResiliencePipeline _pipeline;
    private readonly ILogger<ServiceBusEventPublisher> _logger;

    public ServiceBusEventPublisher(
        ServiceBusClient client,
        IOptions<ServiceBusOptions> options,
        ResiliencePipelineProvider<string> pipelines,
        ILogger<ServiceBusEventPublisher> logger)
    {
        // A sender is thread safe and meant to be reused, so this class is registered as a singleton.
        _sender = client.CreateSender(options.Value.InventoryEventsTopic);
        _pipeline = pipelines.GetPipeline(ResiliencePipelines.Publishing);
        _logger = logger;
    }

    public async Task SendAsync(OutboxMessage outboxMessage, CancellationToken cancellationToken)
    {
        // The body was serialized when the event was stored, so the JSON is exactly what the use case produced.
        var message = new ServiceBusMessage(BinaryData.FromString(outboxMessage.Content))
        {
            MessageId = outboxMessage.Id.ToString(),   // the event id: enables duplicate detection on the topic
            Subject = outboxMessage.EventType,         // subscribers check / filter on this
            ContentType = "application/json",
            CorrelationId = outboxMessage.CorrelationId  // the next service continues logging under this id
        };
        message.ApplicationProperties["eventType"] = outboxMessage.EventType;

        // If every retry fails, or the circuit is open, the exception goes up to the OutboxDispatcher,
        // which keeps the message in the outbox and tries again later.
        await _pipeline.ExecuteAsync(async ct => await _sender.SendMessageAsync(message, ct), cancellationToken);

        _logger.LogInformation("Published {EventType} {EventId} to {Topic}",
            outboxMessage.EventType, outboxMessage.Id, _sender.EntityPath);
    }

    public ValueTask DisposeAsync() => _sender.DisposeAsync();
}
