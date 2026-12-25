namespace Payment.Application.Abstractions;

/// <summary>What we ask the payment provider to charge.</summary>
/// <param name="PaymentId">Our own id. A real provider would use it as an idempotency key, so a retry never charges twice.</param>
public sealed record ChargeRequest(Guid PaymentId, Guid OrderId, string CustomerId, decimal Amount);

public sealed record ChargeResult(bool Succeeded, string? TransactionReference, string? FailureReason)
{
    public static ChargeResult Approved(string transactionReference) => new(true, transactionReference, null);
    public static ChargeResult Declined(string reason) => new(false, null, reason);
}

/// <summary>
/// Port: the external payment provider (Stripe, Razorpay, a bank...).
/// This study project only has a simulated adapter.
/// </summary>
public interface IPaymentGateway
{
    Task<ChargeResult> ChargeAsync(ChargeRequest request, CancellationToken cancellationToken);
}
