using Payment.Application.Abstractions;
using Payment.Infrastructure.Resilience;
using Polly;
using Polly.Registry;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.Infrastructure.Persistence;

/// <summary>
/// Decorator: wraps the real repository and runs every call inside the "database" Polly pipeline.
/// The Application layer still only sees IPaymentRepository, so it has no idea Polly exists.
/// </summary>
public sealed class ResilientPaymentRepository : IPaymentRepository
{
    private readonly IPaymentRepository _inner;
    private readonly ResiliencePipeline _pipeline;

    public ResilientPaymentRepository(IPaymentRepository inner, ResiliencePipelineProvider<string> pipelines)
    {
        _inner = inner;
        _pipeline = pipelines.GetPipeline(ResiliencePipelines.Database);
    }

    public async Task<PaymentEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.GetByIdAsync(id, ct), cancellationToken);

    public async Task<PaymentEntity?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.GetByOrderIdAsync(orderId, ct), cancellationToken);

    // Retrying a failed save is safe: EF Core keeps the changes pending until SaveChanges succeeds.
    public async Task AddAsync(PaymentEntity payment, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.AddAsync(payment, ct), cancellationToken);

    public async Task UpdateAsync(PaymentEntity payment, CancellationToken cancellationToken)
        => await _pipeline.ExecuteAsync(async ct => await _inner.UpdateAsync(payment, ct), cancellationToken);
}
