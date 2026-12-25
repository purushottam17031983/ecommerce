using Payment.Application.Abstractions;

namespace Payment.Application.Payments;

/// <summary>Queries: read one payment, by its own id or by the order it pays for.</summary>
public sealed class GetPaymentHandler
{
    private readonly IPaymentRepository _payments;

    public GetPaymentHandler(IPaymentRepository payments) => _payments = payments;

    public async Task<PaymentDto?> HandleAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByIdAsync(paymentId, cancellationToken);
        return payment is null ? null : PaymentDto.From(payment);
    }

    public async Task<PaymentDto?> HandleByOrderAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByOrderIdAsync(orderId, cancellationToken);
        return payment is null ? null : PaymentDto.From(payment);
    }
}
