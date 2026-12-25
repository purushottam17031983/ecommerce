using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Inventory.Application.Abstractions;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Resilience;
using Polly;
using Polly.CircuitBreaker;
using Polly.Registry;
using Inventory.Infrastructure.Observability;

namespace Inventory.Infrastructure.Outbox;

/// <summary>
/// Background service: every PollInterval it reads unsent OutboxMessages (oldest first) and sends them.
///
/// - Sent: ProcessedOnUtc is set and saved right away.
/// - Send failed (after Polly's retries): Attempts + 1 and LastError are saved, and the batch stops so
///   messages keep their order. The next poll tries again.
/// - Circuit open (Service Bus is down): stop and wait for the next poll, without counting an attempt.
///
/// This gives "at least once": if the app crashes after sending but before saving ProcessedOnUtc,
/// the message is sent again. That is fine: duplicate detection (same MessageId) and idempotent consumers handle it.
/// Run only one instance of a service with this dispatcher, or two could send the same row at the same time.
/// </summary>
public sealed class OutboxDispatcher : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOutboxSender _sender;
    private readonly IClock _clock;
    private readonly OutboxOptions _options;
    private readonly ResiliencePipeline _database;
    private readonly ILogger<OutboxDispatcher> _logger;
    private DateTime _lastCleanupUtc = DateTime.MinValue;

    public OutboxDispatcher(
        IServiceScopeFactory scopeFactory,
        IOutboxSender sender,
        IClock clock,
        IOptions<OutboxOptions> options,
        ResiliencePipelineProvider<string> pipelines,
        ILogger<OutboxDispatcher> logger)
    {
        _scopeFactory = scopeFactory;
        _sender = sender;
        _clock = clock;
        _options = options.Value;
        _database = pipelines.GetPipeline(ResiliencePipelines.Database);
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_options.PollInterval);
        do
        {
            try
            {
                await DispatchPendingAsync(stoppingToken);
                await CleanupIfDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // For example the database is unavailable. Never let the loop die; try again next poll.
                _logger.LogError(ex, "Outbox dispatch failed; will try again");
            }
        }
        while (await WaitForNextTickAsync(timer, stoppingToken));
    }

    /// <summary>Sends one batch. Public so tests can run a single round without the timer.</summary>
    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        var batch = await _database.ExecuteAsync(async ct => await db.Set<OutboxMessage>()
            .Where(m => m.ProcessedOnUtc == null && m.Attempts < _options.MaxAttempts)
            .OrderBy(m => m.OccurredOnUtc).ThenBy(m => m.Id)
            .Take(_options.BatchSize)
            .ToListAsync(ct), cancellationToken);

        var sent = 0;
        foreach (var message in batch)
        {
            // CorrelationId, EventType, MessageId and OrderId on every log line about this message.
            using var logScope = LogScopes.ForOutboxMessage(_logger, message);
            try
            {
                await _sender.SendAsync(message, cancellationToken); // runs inside the Polly publishing pipeline
                message.MarkSent(_clock.UtcNow);
                sent++;
            }
            catch (BrokenCircuitException)
            {
                _logger.LogWarning("Publishing circuit is open; outbox message {MessageId} waits for the next poll", message.Id);
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.MarkFailed($"{ex.GetType().Name}: {ex.Message}");
                if (message.Attempts >= _options.MaxAttempts)
                    _logger.LogError(ex, "Outbox message {MessageId} ({EventType}) failed {Attempts} times and will not be retried automatically",
                        message.Id, message.EventType, message.Attempts);
                else
                    _logger.LogWarning(ex, "Outbox message {MessageId} failed (attempt {Attempts})", message.Id, message.Attempts);
            }
            finally
            {
                // Save after every message, so a crash re-sends at most one message.
                await _database.ExecuteAsync(async ct => await db.SaveChangesAsync(ct), CancellationToken.None);
            }

            if (message.ProcessedOnUtc is null)
                break; // keep the order: do not send newer events while an older one is failing
        }

        if (sent > 0)
            _logger.LogInformation("Outbox sent {Count} message(s)", sent);
        return sent;
    }

    private async Task CleanupIfDueAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        if (now - _lastCleanupUtc < TimeSpan.FromHours(1))
            return;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var cutoff = now - _options.Retention;
        var deleted = await db.Set<OutboxMessage>()
            .Where(m => m.ProcessedOnUtc != null && m.ProcessedOnUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);

        _lastCleanupUtc = now;
        if (deleted > 0)
            _logger.LogInformation("Outbox cleanup removed {Count} sent message(s)", deleted);
    }

    private static async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
