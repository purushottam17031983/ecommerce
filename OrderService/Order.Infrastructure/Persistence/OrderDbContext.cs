using Microsoft.EntityFrameworkCore;
using Order.Infrastructure.Outbox;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.Infrastructure.Persistence;

/// <summary>EF Core unit of work for the Order service, stored in SQLite.</summary>
public sealed class OrderDbContext : DbContext
{
    public OrderDbContext(DbContextOptions<OrderDbContext> options) : base(options) { }

    public DbSet<OrderEntity> Orders => Set<OrderEntity>();

    /// <summary>Events waiting to be sent (Outbox pattern), saved in the same transaction as the data above.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // All mapping lives in Configurations/, so the Domain classes stay free of EF attributes.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderDbContext).Assembly);
    }
}
