using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.Application.Payments;

public sealed record PaymentDto(
    Guid Id,
    Guid OrderId,
    string CustomerId,
    decimal Amount,
    string Status,
    DateTime CreatedAtUtc,
    DateTime? ProcessedAtUtc,
    string? TransactionReference,
    string? FailureReason)
{
    public static PaymentDto From(PaymentEntity payment) => new(
        payment.Id,
        payment.OrderId,
        payment.CustomerId,
        payment.Amount,
        payment.Status.ToString(),
        payment.CreatedAtUtc,
        payment.ProcessedAtUtc,
        payment.TransactionReference,
        payment.FailureReason);
}
