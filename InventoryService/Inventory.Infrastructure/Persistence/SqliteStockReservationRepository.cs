using Inventory.Application.Abstractions;
using Inventory.Domain.Reservations;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>Adapter for the IStockReservationRepository port, backed by EF Core and SQLite.</summary>
public sealed class SqliteStockReservationRepository : IStockReservationRepository
{
    private readonly InventoryDbContext _db;

    public SqliteStockReservationRepository(InventoryDbContext db) => _db = db;

    public Task<StockReservation?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken)
        => _db.StockReservations.FirstOrDefaultAsync(r => r.OrderId == orderId, cancellationToken); // owned Lines load automatically

    public void Add(StockReservation reservation) => _db.StockReservations.Add(reservation); // saved by IUnitOfWork
}
