using Order.Application.Abstractions;
using Order.Infrastructure.Resilience;
using Polly;
using Polly.Registry;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.Infrastructure.Persistence;

/// <summary>
/// Decorator: wraps the real repository and runs every call inside the "database" Polly pipeline.
/// The Application layer still only sees IOrderRepository, so it has no idea Polly exists.
/// </summary>
public sealed class ResilientOrderRepository : IOrderRepository
{
    private readonly IOrderRepository _inner;
    private readonly ResiliencePipeline _pipeline;

    public ResilientOrderRepository(IOrderRepository inner, ResiliencePipelineProvider<string> pipelines)
    {
        _inner = inner;
        _pipeline = pipelines.GetPipeline(ResiliencePipelines.Database);
    }

    public async Task<OrderEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.GetByIdAsync(id, ct), cancellationToken);

    // Retrying a failed save is safe: EF Core keeps the changes pending until SaveChanges succeeds.
    public async Task AddAsync(OrderEntity order, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.AddAsync(order, ct), cancellationToken);

    public async Task UpdateAsync(OrderEntity order, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.UpdateAsync(order, ct), cancellationToken);
}
