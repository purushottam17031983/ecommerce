using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Inventory.Infrastructure.Resilience;
using Polly;
using Polly.Registry;

namespace Inventory.Infrastructure.Messaging;

/// <summary>One message as it sits in the dead-letter queue.</summary>
public sealed record DeadLetteredMessage(
    long SequenceNumber,
    string MessageId,
    string? Subject,
    string? DeadLetterReason,
    string? DeadLetterErrorDescription,
    int DeliveryCount,
    DateTimeOffset EnqueuedTime,
    string Body);

/// <summary>
/// Looks at and replays this service's dead-letter queue (order-events/inventory-service/$DeadLetterQueue).
/// Typical use: the database was down for an hour, messages ran out of attempts and were dead-lettered.
/// Once it is fixed, replay them and they are processed normally.
/// </summary>
public sealed class DeadLetterQueueService
{
    private readonly ServiceBusClient _client;
    private readonly string _topic;
    private readonly string _subscription;
    private readonly ResiliencePipeline _publishing;
    private readonly ILogger<DeadLetterQueueService> _logger;

    public DeadLetterQueueService(
        ServiceBusClient client,
        IOptions<ServiceBusOptions> options,
        ResiliencePipelineProvider<string> pipelines,
        ILogger<DeadLetterQueueService> logger)
    {
        _client = client;
        _topic = options.Value.OrderEventsTopic;
        _subscription = options.Value.OrderEventsSubscription;
        _publishing = pipelines.GetPipeline(ResiliencePipelines.Publishing);
        _logger = logger;
    }

    /// <summary>Reads messages without removing or locking them.</summary>
    public async Task<IReadOnlyList<DeadLetteredMessage>> PeekAsync(int maxMessages, CancellationToken cancellationToken)
    {
        await using var receiver = CreateDeadLetterReceiver();
        var messages = await receiver.PeekMessagesAsync(maxMessages, cancellationToken: cancellationToken);

        return messages.Select(m => new DeadLetteredMessage(
                m.SequenceNumber, m.MessageId, m.Subject, m.DeadLetterReason, m.DeadLetterErrorDescription,
                m.DeliveryCount, m.EnqueuedTime, m.Body.ToString()))
            .ToList();
    }

    /// <summary>
    /// Sends up to maxMessages dead-lettered messages back to the topic, marked for this subscription only,
    /// and removes each from the dead-letter queue only after its copy was sent.
    /// </summary>
    public async Task<int> ReplayAsync(int maxMessages, CancellationToken cancellationToken)
    {
        await using var receiver = CreateDeadLetterReceiver();
        await using var sender = _client.CreateSender(_topic);

        var replayed = 0;
        while (replayed < maxMessages)
        {
            var batch = await receiver.ReceiveMessagesAsync(
                Math.Min(maxMessages - replayed, 50), TimeSpan.FromSeconds(5), cancellationToken);
            if (batch.Count == 0)
                break; // queue is empty

            foreach (var dead in batch)
            {
                var copy = CreateReplayCopy(dead);
                await _publishing.ExecuteAsync(async ct => await sender.SendMessageAsync(copy, ct), cancellationToken);
                await receiver.CompleteMessageAsync(dead, cancellationToken);
                replayed++;

                _logger.LogInformation("Replayed dead-lettered message {MessageId} ({Reason}) as {NewMessageId}",
                    dead.MessageId, dead.DeadLetterReason, copy.MessageId);
            }
        }

        return replayed;
    }

    private ServiceBusReceiver CreateDeadLetterReceiver() =>
        _client.CreateReceiver(_topic, _subscription, new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });

    private ServiceBusMessage CreateReplayCopy(ServiceBusReceivedMessage dead)
    {
        // This constructor copies body, subject, content type and application properties.
        var copy = new ServiceBusMessage(dead)
        {
            // A new id, or topic duplicate detection could silently drop the copy as a repeat.
            MessageId = Guid.NewGuid().ToString()
        };

        copy.ApplicationProperties.Remove("DeadLetterReason");
        copy.ApplicationProperties.Remove("DeadLetterErrorDescription");
        copy.ApplicationProperties.Remove("LastError");

        copy.ApplicationProperties[ReplayRouting.ReplayTargetProperty] = _subscription;
        if (!copy.ApplicationProperties.ContainsKey(ReplayRouting.OriginalMessageIdProperty))
            copy.ApplicationProperties[ReplayRouting.OriginalMessageIdProperty] = dead.MessageId;

        var replayCount = dead.ApplicationProperties.TryGetValue(ReplayRouting.ReplayCountProperty, out var value) && value is int count ? count : 0;
        copy.ApplicationProperties[ReplayRouting.ReplayCountProperty] = replayCount + 1;

        return copy;
    }
}
