using Microsoft.EntityFrameworkCore;
using Payment.Application.Abstractions;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.Infrastructure.Persistence;

/// <summary>Adapter for the IPaymentRepository port, backed by EF Core and SQLite.</summary>
public sealed class SqlitePaymentRepository : IPaymentRepository
{
    private readonly PaymentDbContext _db;

    public SqlitePaymentRepository(PaymentDbContext db) => _db = db;

    public Task<PaymentEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => _db.Payments.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<PaymentEntity?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken)
        => _db.Payments.FirstOrDefaultAsync(p => p.OrderId == orderId, cancellationToken);

    public async Task AddAsync(PaymentEntity payment, CancellationToken cancellationToken)
    {
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(PaymentEntity payment, CancellationToken cancellationToken)
    {
        // The payment was loaded or added by this DbContext, so EF already tracks its changes.
        if (_db.Entry(payment).State == EntityState.Detached)
            _db.Payments.Update(payment);

        await _db.SaveChangesAsync(cancellationToken);
    }
}
