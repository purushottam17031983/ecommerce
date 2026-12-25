using Inventory.Application.Abstractions;
using Inventory.Application.IntegrationEvents;
using Inventory.Domain.Products;
using Inventory.Domain.Reservations;

namespace Inventory.UnitTests.Fakes;

public sealed class FakeProductRepository : IProductRepository
{
    public Dictionary<string, Product> Products { get; } = new();

    public Task<Product?> GetByIdAsync(string id, CancellationToken ct) =>
        Task.FromResult(Products.TryGetValue(id, out var p) ? p : null);

    public Task<IReadOnlyDictionary<string, Product>> GetByIdsAsync(IEnumerable<string> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, Product>>(
            ids.Where(Products.ContainsKey).ToDictionary(id => id, id => Products[id]));

    public Task<IReadOnlyList<Product>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Product>>(Products.Values.ToList());

    public void Add(Product product) => Products.Add(product.Id, product);
}

public sealed class FakeStockReservationRepository : IStockReservationRepository
{
    public List<StockReservation> Reservations { get; } = new();

    public Task<StockReservation?> GetByOrderIdAsync(Guid orderId, CancellationToken ct) =>
        Task.FromResult(Reservations.FirstOrDefault(r => r.OrderId == orderId));

    public void Add(StockReservation reservation) => Reservations.Add(reservation);
}

public sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    public Task SaveChangesAsync(CancellationToken ct)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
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
