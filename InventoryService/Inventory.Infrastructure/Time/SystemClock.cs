using Inventory.Application.Abstractions;

namespace Inventory.Infrastructure.Time;

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
