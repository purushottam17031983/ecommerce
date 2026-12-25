using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Order.Application.IntegrationEvents;
using Order.Application.Orders;
using Order.Infrastructure.Resilience;
using Polly;
using Polly.Registry;
using Order.Infrastructure.Observability;

namespace Order.Infrastructure.Messaging;

/// <summary>
/// Hosted service that listens to the payment topic subscription and marks orders as paid.
/// This is a "driving" adapter: it receives input from outside and calls a use case.
///
/// What happens when handling fails:
/// 1. Polly retries the handler a few times in memory (short waits, fresh DI scope each try).
/// 2. Still failing: the message is abandoned, so Service Bus delivers it again later (DeliveryCount + 1).
/// 3. After ResilienceOptions.MaxDeliveryAttempts deliveries it is dead-lettered with the real error.
/// 4. Errors that can never succeed (bad JSON, broken business rule) are dead-lettered at once.
/// 5. When the circuit breaker opens, the consumer pauses for BreakDuration instead of burning messages.
/// </summary>
public sealed class PaymentCompletedConsumer : BackgroundService
{
    private const string PaymentCompleted = "PaymentCompleted";
    private const int MaxPropertyLength = 1000;

    private readonly ServiceBusProcessor _processor;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ResiliencePipeline _pipeline;
    private readonly ResilienceOptions _resilience;
    private readonly string _subscription;
    private readonly ILogger<PaymentCompletedConsumer> _logger;

    private CancellationToken _stoppingToken;
    private int _paused; // 1 while the processor is paused because a circuit is open

    public PaymentCompletedConsumer(
        ServiceBusClient client,
        IOptions<ServiceBusOptions> options,
        IOptions<ResilienceOptions> resilience,
        ResiliencePipelineProvider<string> pipelines,
        IServiceScopeFactory scopeFactory,
        ILogger<PaymentCompletedConsumer> logger)
    {
        var settings = options.Value;
        _subscription = settings.PaymentEventsSubscription;
        _processor = client.CreateProcessor(
            settings.PaymentEventsTopic,
            settings.PaymentEventsSubscription,
            new ServiceBusProcessorOptions
            {
                AutoCompleteMessages = false,             // we settle each message ourselves
                MaxConcurrentCalls = settings.MaxConcurrentCalls
            });
        _scopeFactory = scopeFactory;
        _pipeline = pipelines.GetPipeline(ResiliencePipelines.MessageHandling);
        _resilience = resilience.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _stoppingToken = stoppingToken;
        _processor.ProcessMessageAsync += HandleMessageAsync;
        _processor.ProcessErrorAsync += HandleErrorAsync;

        await _processor.StartProcessingAsync(stoppingToken);
        _logger.LogInformation("Listening on {Path}", _processor.EntityPath);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // app is shutting down
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken); // cancels the stopping token first, so a paused consumer will not restart
        await _processor.StopProcessingAsync(cancellationToken);
        await _processor.DisposeAsync();
    }

    private async Task HandleMessageAsync(ProcessMessageEventArgs args)
    {
        var message = args.Message;
        // Continue the sender's correlation id: in logs, and on any event published while handling this message.
        using var logScope = LogScopes.ForIncomingMessage(_logger, message);

        if (ReplayRouting.IsForAnotherSubscription(message.ApplicationProperties, _subscription))
        {
            // A dead-letter replay meant for another service on the same topic: not ours, just remove it.
            await args.CompleteMessageAsync(message, args.CancellationToken);
            return;
        }

        if (message.Subject != PaymentCompleted)
        {
            await args.DeadLetterMessageAsync(message, "UnknownEventType",
                $"Expected subject '{PaymentCompleted}' but got '{message.Subject}'.");
            return;
        }

        PaymentCompletedIntegrationEvent? payment;
        try
        {
            payment = message.Body.ToObjectFromJson<PaymentCompletedIntegrationEvent>(MessagingJson.Options);
        }
        catch (JsonException ex)
        {
            // A malformed message will never succeed, so do not retry it.
            await args.DeadLetterMessageAsync(message, "InvalidJson", ex.Message);
            return;
        }

        if (payment is null || payment.OrderId == Guid.Empty)
        {
            await args.DeadLetterMessageAsync(message, "InvalidPayload", "OrderId is missing.");
            return;
        }

        using var orderScope = LogScopes.ForOrder(_logger, payment.OrderId);

        try
        {
            var result = await _pipeline.ExecuteAsync(async ct =>
            {
                // A new scope (so a new DbContext) for every try: a failed try leaves nothing half-tracked behind.
                using var scope = _scopeFactory.CreateScope();
                var handler = scope.ServiceProvider.GetRequiredService<MarkOrderPaidHandler>();
                return await handler.HandleAsync(new MarkOrderPaidCommand(payment.OrderId, payment.PaymentId, payment.Amount), ct);
            }, args.CancellationToken);

            if (result == MarkOrderPaidResult.OrderNotFound)
            {
                await args.DeadLetterMessageAsync(message, "OrderNotFound", $"Order {payment.OrderId} does not exist.");
                return;
            }

            await args.CompleteMessageAsync(message, args.CancellationToken);
            _logger.LogInformation("Order {OrderId} marked as paid (payment {PaymentId})", payment.OrderId, payment.PaymentId);
        }
        catch (Exception ex) when (!args.CancellationToken.IsCancellationRequested)
        {
            await HandleFailureAsync(args, ex);
        }
    }

    private async Task HandleFailureAsync(ProcessMessageEventArgs args, Exception ex)
    {
        var message = args.Message;
        var decision = MessageFailurePolicy.Decide(ex, message.DeliveryCount, _resilience.MaxDeliveryAttempts);
        var error = Truncate($"{ex.GetType().Name}: {ex.Message}");

        switch (decision.Action)
        {
            case MessageFailureAction.DeadLetter:
                _logger.LogError(ex, "Dead-lettering message {MessageId} after {DeliveryCount} deliveries ({Reason})",
                    message.MessageId, message.DeliveryCount, decision.DeadLetterReason);
                await args.DeadLetterMessageAsync(message, decision.DeadLetterReason!, error);
                break;

            case MessageFailureAction.PauseAndAbandon:
                _logger.LogWarning("Circuit is open; abandoning message {MessageId} and pausing the consumer", message.MessageId);
                await args.AbandonMessageAsync(message, LastError(error));
                PauseProcessing();
                break;

            default:
                _logger.LogWarning(ex, "Message {MessageId} failed on delivery {DeliveryCount} of {Max}; Service Bus will deliver it again",
                    message.MessageId, message.DeliveryCount, _resilience.MaxDeliveryAttempts);
                // Record the error on the message itself, so it is visible if the message ends up dead-lettered.
                await args.AbandonMessageAsync(message, LastError(error));
                break;
        }
    }

    /// <summary>
    /// Stops pulling messages for the circuit breaker's BreakDuration, then starts again.
    /// Runs in the background: StopProcessingAsync waits for running handlers, including the one calling this.
    /// </summary>
    private void PauseProcessing()
    {
        if (Interlocked.Exchange(ref _paused, 1) == 1)
            return; // already paused

        var pause = _resilience.MessageHandling.BreakDuration;
        _ = Task.Run(async () =>
        {
            try
            {
                await _processor.StopProcessingAsync(_stoppingToken);
                _logger.LogWarning("Consumer paused for {Pause}", pause);
                await Task.Delay(pause, _stoppingToken);
                await _processor.StartProcessingAsync(_stoppingToken);
                _logger.LogInformation("Consumer resumed on {Path}", _processor.EntityPath);
            }
            catch (OperationCanceledException)
            {
                // app is shutting down
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not pause or resume the consumer");
            }
            finally
            {
                Interlocked.Exchange(ref _paused, 0);
            }
        });
    }

    private static Dictionary<string, object> LastError(string error) => new() { ["LastError"] = error };

    private static string Truncate(string text) => text.Length <= MaxPropertyLength ? text : text[..MaxPropertyLength];

    private Task HandleErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.LogError(args.Exception, "Service Bus error on {EntityPath} ({Source})", args.EntityPath, args.ErrorSource);
        return Task.CompletedTask;
    }
}
