using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.Application.Abstractions;

/// <summary>Port: how the application stores and loads payments. Infrastructure provides the adapter.</summary>
public interface IPaymentRepository
{
    Task<PaymentEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>There is at most one payment per order (enforced by a unique index).</summary>
    Task<PaymentEntity?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken);

    Task AddAsync(PaymentEntity payment, CancellationToken cancellationToken);
    Task UpdateAsync(PaymentEntity payment, CancellationToken cancellationToken);
}
