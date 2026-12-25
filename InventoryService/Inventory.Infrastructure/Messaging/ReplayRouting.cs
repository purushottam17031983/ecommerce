namespace Inventory.Infrastructure.Messaging;

/// <summary>
/// A replayed dead-letter message is sent back to its topic, so every subscription on that topic receives it.
/// It carries the name of the one subscription it is meant for; every other consumer completes it and moves on.
/// (In Azure you could also add a SQL filter on each subscription so the others never receive it.)
/// </summary>
public static class ReplayRouting
{
    public const string ReplayTargetProperty = "ReplayTarget";
    public const string OriginalMessageIdProperty = "OriginalMessageId";
    public const string ReplayCountProperty = "ReplayCount";

    public static bool IsForAnotherSubscription(IReadOnlyDictionary<string, object> applicationProperties, string subscription) =>
        applicationProperties.TryGetValue(ReplayTargetProperty, out var target)
        && target is string name
        && !string.Equals(name, subscription, StringComparison.OrdinalIgnoreCase);
}
