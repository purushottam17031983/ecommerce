using Payment.Application.Abstractions;
using Payment.Application.IntegrationEvents;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.UnitTests.Fakes;

public sealed class FakePaymentRepository : IPaymentRepository
{
    public Dictionary<Guid, PaymentEntity> Payments { get; } = new();

    public Task<PaymentEntity?> GetByIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Payments.TryGetValue(id, out var p) ? p : null);

    public Task<PaymentEntity?> GetByOrderIdAsync(Guid orderId, CancellationToken ct) =>
        Task.FromResult(Payments.Values.FirstOrDefault(p => p.OrderId == orderId));

    public Task AddAsync(PaymentEntity payment, CancellationToken ct) { Payments.Add(payment.Id, payment); return Task.CompletedTask; }

    public Task UpdateAsync(PaymentEntity payment, CancellationToken ct) { Payments[payment.Id] = payment; return Task.CompletedTask; }
}

public sealed class FakePaymentGateway : IPaymentGateway
{
    public bool Approve { get; set; } = true;
    public List<ChargeRequest> Charges { get; } = new();

    public Task<ChargeResult> ChargeAsync(ChargeRequest request, CancellationToken ct)
    {
        Charges.Add(request);
        return Task.FromResult(Approve ? ChargeResult.Approved("TX-1") : ChargeResult.Declined("Card declined"));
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
