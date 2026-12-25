using OrderEntity = Order.Domain.Orders.Order;

namespace Order.Application.Abstractions;

/// <summary>Port: how the application stores and loads orders. Infrastructure provides the adapter.</summary>
public interface IOrderRepository
{
    Task<OrderEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task AddAsync(OrderEntity order, CancellationToken cancellationToken);
    Task UpdateAsync(OrderEntity order, CancellationToken cancellationToken);
}
