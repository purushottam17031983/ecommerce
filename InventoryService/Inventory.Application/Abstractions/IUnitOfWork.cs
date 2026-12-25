namespace Inventory.Application.Abstractions;

/// <summary>
/// Port: save every change made through the repositories in one transaction.
/// Unlike the Order and Payment services, a reservation changes a StockReservation and several
/// Products together, so the repositories do not save on their own.
/// </summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
