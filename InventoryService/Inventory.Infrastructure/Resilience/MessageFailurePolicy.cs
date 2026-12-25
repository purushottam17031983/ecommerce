using Inventory.Domain.Common;
using Polly.CircuitBreaker;

namespace Inventory.Infrastructure.Resilience;

public enum MessageFailureAction
{
    /// <summary>Give the message back to Service Bus so it is delivered again later.</summary>
    Abandon,

    /// <summary>Abandon it, and also pause the consumer because the circuit is open.</summary>
    PauseAndAbandon,

    /// <summary>Move it to the dead-letter queue: it will not succeed by trying again.</summary>
    DeadLetter
}

public sealed record MessageFailureDecision(MessageFailureAction Action, string? DeadLetterReason = null);

/// <summary>
/// What a consumer does with a message whose handler still failed after Polly's in-process retries.
/// Kept as a small pure function so the rules are easy to read and to unit test.
/// </summary>
public static class MessageFailurePolicy
{
    public static MessageFailureDecision Decide(Exception exception, int deliveryCount, int maxDeliveryAttempts)
    {
        if (exception is DomainException)
            return new(MessageFailureAction.DeadLetter, "BusinessRuleViolation");

        // DeliveryCount starts at 1 and Service Bus adds 1 each time the message is abandoned.
        if (deliveryCount >= maxDeliveryAttempts)
            return new(MessageFailureAction.DeadLetter, "MaxDeliveryAttemptsExceeded");

        if (exception is BrokenCircuitException)
            return new(MessageFailureAction.PauseAndAbandon);

        return new(MessageFailureAction.Abandon);
    }
}
