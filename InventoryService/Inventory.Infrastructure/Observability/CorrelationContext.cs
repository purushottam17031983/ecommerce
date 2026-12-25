namespace Inventory.Infrastructure.Observability;

/// <summary>
/// The correlation id of the work that is running right now: one HTTP request, or one Service Bus message.
///
/// It is stored in an AsyncLocal, so it flows through every await in the same request or message,
/// without passing it as a parameter through the Application layer (which stays unaware of it).
///
/// Where it is set:
/// - HTTP: CorrelationIdMiddleware (Api), from the X-Correlation-ID request header or a new id.
/// - Service Bus: the consumers, from the incoming message's CorrelationId.
/// Where it is read:
/// - OutboxEventPublisher stores it on each OutboxMessage.
/// - The Service Bus sender copies it to the outgoing message's CorrelationId.
/// So one id follows an order from the first HTTP call through every service that handles it.
/// </summary>
public static class CorrelationContext
{
    public const string HeaderName = "X-Correlation-ID";
    public const int MaxLength = 64;

    private static readonly AsyncLocal<string?> CurrentId = new();

    public static string? Current => CurrentId.Value;

    /// <summary>Sets the id until the returned object is disposed, then restores the previous one.</summary>
    public static IDisposable Begin(string correlationId)
    {
        var previous = CurrentId.Value;
        CurrentId.Value = correlationId;
        return new Restore(previous);
    }

    /// <summary>Accepts an id from outside (header, message) only if it is short and plain; otherwise returns null.</summary>
    public static string? Sanitize(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate) || candidate.Length > MaxLength)
            return null;
        foreach (var c in candidate)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':'))
                return null;
        }
        return candidate;
    }

    public static string NewId() => Guid.NewGuid().ToString("N");

    private sealed class Restore : IDisposable
    {
        private readonly string? _previous;
        public Restore(string? previous) => _previous = previous;
        public void Dispose() => CurrentId.Value = _previous;
    }
}
