using Inventory.Application.Abstractions;
using Inventory.Domain.Products;
using Inventory.Domain.Reservations;
using Microsoft.EntityFrameworkCore;
using Inventory.Infrastructure.Outbox;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// EF Core unit of work for the Inventory service, stored in its own SQLite file.
/// It is also the adapter for the IUnitOfWork port: SaveChangesAsync writes every tracked change
/// (a new reservation and the products it reserved) in one transaction.
/// </summary>
public sealed class InventoryDbContext : DbContext, IUnitOfWork
{
    public InventoryDbContext(DbContextOptions<InventoryDbContext> options) : base(options) { }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();

    /// <summary>Events waiting to be sent (Outbox pattern), saved in the same transaction as the data above.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // All mapping lives in Configurations/, so the Domain classes stay free of EF attributes.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
    }
}
