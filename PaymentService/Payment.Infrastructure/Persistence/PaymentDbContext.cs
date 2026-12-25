using Microsoft.EntityFrameworkCore;
using Payment.Infrastructure.Outbox;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.Infrastructure.Persistence;

/// <summary>EF Core unit of work for the Payment service, stored in its own SQLite file.</summary>
public sealed class PaymentDbContext : DbContext
{
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options) { }

    public DbSet<PaymentEntity> Payments => Set<PaymentEntity>();

    /// <summary>Events waiting to be sent (Outbox pattern), saved in the same transaction as the data above.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // All mapping lives in Configurations/, so the Domain classes stay free of EF attributes.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);
    }
}
