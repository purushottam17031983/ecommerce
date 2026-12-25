using Order.Application.Abstractions;
using Order.Application.IntegrationEvents;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.UnitTests.Fakes;

public sealed class FakeOrderRepository : IOrderRepository
{
    public Dictionary<Guid, OrderEntity> Orders { get; } = new();

    public Task<OrderEntity?> GetByIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Orders.TryGetValue(id, out var o) ? o : null);

    public Task AddAsync(OrderEntity order, CancellationToken ct) { Orders.Add(order.Id, order); return Task.CompletedTask; }

    public Task UpdateAsync(OrderEntity order, CancellationToken ct) { Orders[order.Id] = order; return Task.CompletedTask; }
}

public sealed class FakeEventPublisher : IEventPublisher
{
    public List<IIntegrationEvent> Published { get; } = new();

    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken ct)
    {
        Published.Add(integrationEvent);
        return Task.CompletedTask;
    }
}

public sealed class FixedClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
}
