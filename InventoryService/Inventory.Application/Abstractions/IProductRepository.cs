using Inventory.Domain.Products;

namespace Inventory.Application.Abstractions;

/// <summary>Port: how the application loads and adds products. Changes are saved by IUnitOfWork.</summary>
public interface IProductRepository
{
    Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken);

    /// <summary>Products with these ids, keyed by id. Ids that do not exist are simply missing.</summary>
    Task<IReadOnlyDictionary<string, Product>> GetByIdsAsync(IEnumerable<string> ids, CancellationToken cancellationToken);

    Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken);

    void Add(Product product);
}
