namespace Inventory.Application.Abstractions;

/// <summary>Port for the current time, so tests can control it.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
}
