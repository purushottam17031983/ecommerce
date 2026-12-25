using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Payment.Application.Abstractions;

namespace Payment.Infrastructure.Payments;

/// <summary>
/// Fake adapter for the IPaymentGateway port. No money moves: it waits a little, then approves
/// any amount up to PaymentGateway:ApproveUpTo and declines the rest.
/// Replace it with a real provider's adapter without touching Domain or Application.
/// </summary>
public sealed class SimulatedPaymentGateway : IPaymentGateway
{
    private readonly SimulatedPaymentGatewayOptions _options;
    private readonly ILogger<SimulatedPaymentGateway> _logger;

    public SimulatedPaymentGateway(IOptions<SimulatedPaymentGatewayOptions> options, ILogger<SimulatedPaymentGateway> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ChargeResult> ChargeAsync(ChargeRequest request, CancellationToken cancellationToken)
    {
        if (_options.ProcessingDelayMs > 0)
            await Task.Delay(_options.ProcessingDelayMs, cancellationToken);

        if (request.Amount > _options.ApproveUpTo)
        {
            _logger.LogInformation("Simulated gateway declined {Amount} for order {OrderId}", request.Amount, request.OrderId);
            return ChargeResult.Declined($"Amount {request.Amount} is above the simulated limit of {_options.ApproveUpTo}.");
        }

        var reference = $"SIM-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
        _logger.LogInformation("Simulated gateway approved {Amount} for order {OrderId} ({Reference})",
            request.Amount, request.OrderId, reference);
        return ChargeResult.Approved(reference);
    }
}
