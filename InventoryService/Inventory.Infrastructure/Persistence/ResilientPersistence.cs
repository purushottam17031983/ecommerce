using Inventory.Application.Abstractions;
using Inventory.Domain.Products;
using Inventory.Domain.Reservations;
using Inventory.Infrastructure.Resilience;
using Polly;
using Polly.Registry;

namespace Inventory.Infrastructure.Persistence;

// Decorators: each wraps the real adapter and runs its database calls inside the "database" Polly pipeline.
// The Application layer still only sees the ports, so it has no idea Polly exists.
// Add(...) only tracks an entity in memory, so it needs no retry; the database is touched in SaveChangesAsync.

public sealed class ResilientProductRepository : IProductRepository
{
    private readonly IProductRepository _inner;
    private readonly ResiliencePipeline _pipeline;

    public ResilientProductRepository(IProductRepository inner, ResiliencePipelineProvider<string> pipelines)
    {
        _inner = inner;
        _pipeline = pipelines.GetPipeline(ResiliencePipelines.Database);
    }

    public async Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.GetByIdAsync(id, ct), cancellationToken);

    public async Task<IReadOnlyDictionary<string, Product>> GetByIdsAsync(IEnumerable<string> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.ToList(); // enumerate once, so every retry asks for the same ids
        return await _pipeline.ExecuteAsync(async ct => await _inner.GetByIdsAsync(wanted, ct), cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.ListAsync(ct), cancellationToken);

    public void Add(Product product) => _inner.Add(product);
}

public sealed class ResilientStockReservationRepository : IStockReservationRepository
{
    private readonly IStockReservationRepository _inner;
    private readonly ResiliencePipeline _pipeline;

    public ResilientStockReservationRepository(IStockReservationRepository inner, ResiliencePipelineProvider<string> pipelines)
    {
        _inner = inner;
        _pipeline = pipelines.GetPipeline(ResiliencePipelines.Database);
    }

    public async Task<StockReservation?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.GetByOrderIdAsync(orderId, ct), cancellationToken);

    public void Add(StockReservation reservation) => _inner.Add(reservation);
}

/// <summary>
/// Retrying SaveChanges is safe when SQLite was busy: EF Core keeps the changes pending until a save succeeds.
/// A concurrency conflict (stock changed by someone else) is NOT retried here: saving the same numbers
/// again would fail again. The consumer's pipeline retries the whole use case with fresh data instead.
/// </summary>
public sealed class ResilientUnitOfWork : IUnitOfWork
{
    private readonly IUnitOfWork _inner;
    private readonly ResiliencePipeline _pipeline;

    public ResilientUnitOfWork(IUnitOfWork inner, ResiliencePipelineProvider<string> pipelines)
    {
        _inner = inner;
        _pipeline = pipelines.GetPipeline(ResiliencePipelines.Database);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.SaveChangesAsync(ct), cancellationToken);
}
