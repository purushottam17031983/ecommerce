using Inventory.Domain.Reservations;

namespace Inventory.Application.Abstractions;

/// <summary>Port: how the application loads and adds reservations. Changes are saved by IUnitOfWork.</summary>
public interface IStockReservationRepository
{
    /// <summary>There is at most one reservation per order (enforced by a unique index).</summary>
    Task<StockReservation?> GetByOrderIdAsync(Guid orderId, CancellationToken cancellationToken);

    void Add(StockReservation reservation);
}
