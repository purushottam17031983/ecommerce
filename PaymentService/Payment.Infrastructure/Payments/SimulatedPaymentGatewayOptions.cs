namespace Payment.Infrastructure.Payments;

/// <summary>Bound from the "PaymentGateway" section of configuration.</summary>
public sealed class SimulatedPaymentGatewayOptions
{
    public const string SectionName = "PaymentGateway";

    /// <summary>Charges above this amount are declined, so you can try the failure path.</summary>
    public decimal ApproveUpTo { get; set; } = 10_000m;

    /// <summary>Pretend network latency of the provider, in milliseconds.</summary>
    public int ProcessingDelayMs { get; set; } = 500;
}
