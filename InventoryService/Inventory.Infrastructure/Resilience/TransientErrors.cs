using Azure.Messaging.ServiceBus;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Inventory.Domain.Common;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Inventory.Infrastructure.Resilience;

/// <summary>
/// Decides which exceptions are worth retrying. This is the most important part of any retry policy:
/// retrying a permanent error (bad data, broken business rule) only wastes time and hides the problem.
/// </summary>
public static class TransientErrors
{
    // SQLite result codes, see https://www.sqlite.org/rescode.html
    private const int SqliteBusy = 5;   // another connection is writing to the file
    private const int SqliteLocked = 6; // a table is locked inside the same connection

    /// <summary>Service Bus tells us itself whether an error is temporary (throttling, network, server busy).</summary>
    public static bool IsTransientServiceBus(Exception exception) => exception switch
    {
        ServiceBusException serviceBus => serviceBus.IsTransient,
        TimeoutRejectedException => true, // our own Polly timeout fired
        TimeoutException => true,
        _ => false
    };

    /// <summary>SQLite is a file: "busy" or "locked" means someone else is writing right now. Wait and try again.</summary>
    public static bool IsTransientDatabase(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => false, // data changed under us: repeating the same save cannot fix it
        SqliteException { SqliteErrorCode: SqliteBusy or SqliteLocked } => true,
        DbUpdateException { InnerException: SqliteException { SqliteErrorCode: SqliteBusy or SqliteLocked } } => true,
        TimeoutException => true,
        _ => false
    };

    /// <summary>
    /// Retry the whole message handler for anything except:
    /// a broken business rule (permanent), an open circuit (retrying now is pointless), or shutdown.
    /// </summary>
    public static bool ShouldRetryMessage(Exception exception) =>
        exception is not (DomainException or BrokenCircuitException or OperationCanceledException);

    /// <summary>Failures that tell the consumer's circuit breaker "something downstream is unhealthy".</summary>
    public static bool IsMessageHandlingFailure(Exception exception) =>
        exception is not (DomainException or OperationCanceledException);
}
