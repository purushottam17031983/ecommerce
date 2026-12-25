using Inventory.Application.Abstractions;
using Inventory.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>Adapter for the IProductRepository port, backed by EF Core and SQLite.</summary>
public sealed class SqliteProductRepository : IProductRepository
{
    private readonly InventoryDbContext _db;

    public SqliteProductRepository(InventoryDbContext db) => _db = db;

    public Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken)
        => _db.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyDictionary<string, Product>> GetByIdsAsync(IEnumerable<string> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.ToList();
        return await _db.Products.Where(p => wanted.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken)
        => await _db.Products.AsNoTracking().OrderBy(p => p.Id).ToListAsync(cancellationToken);

    public void Add(Product product) => _db.Products.Add(product); // saved by IUnitOfWork
}
