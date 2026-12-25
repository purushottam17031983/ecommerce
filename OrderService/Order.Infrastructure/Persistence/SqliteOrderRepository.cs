using Microsoft.EntityFrameworkCore;
using Order.Application.Abstractions;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.Infrastructure.Persistence;

/// <summary>
/// Adapter for the IOrderRepository port, backed by EF Core and SQLite.
/// Domain and Application did not change when this replaced the in-memory version.
/// </summary>
public sealed class SqliteOrderRepository : IOrderRepository
{
    private readonly OrderDbContext _db;

    public SqliteOrderRepository(OrderDbContext db) => _db = db;

    public Task<OrderEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => _db.Orders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken); // owned Lines load automatically

    public async Task AddAsync(OrderEntity order, CancellationToken cancellationToken)
    {
        _db.Orders.Add(order);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(OrderEntity order, CancellationToken cancellationToken)
    {
        // The order was loaded by this DbContext, so EF already tracks its changes.
        if (_db.Entry(order).State == EntityState.Detached)
            _db.Orders.Update(order);

        await _db.SaveChangesAsync(cancellationToken);
    }
}
