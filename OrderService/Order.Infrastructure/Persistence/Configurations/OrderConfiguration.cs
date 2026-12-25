using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Order.Domain.Orders;
using OrderEntity = Order.Domain.Orders.Order;

namespace Order.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the Order aggregate to tables without changing the domain model.
/// EF Core uses the private constructor and backing fields, so the domain keeps its encapsulation.
/// </summary>
internal sealed class OrderConfiguration : IEntityTypeConfiguration<OrderEntity>
{
    // SQLite stores dates as text without a time zone. Mark them as UTC again when reading.
    private static readonly ValueConverter<DateTime, DateTime> Utc =
        new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, DateTime?> NullableUtc =
        new(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    public void Configure(EntityTypeBuilder<OrderEntity> builder)
    {
        builder.ToTable("Orders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();

        builder.Property(o => o.CustomerId).HasMaxLength(100).IsRequired();
        builder.Property(o => o.CreatedAtUtc).HasConversion(Utc).IsRequired();
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20); // readable in the DB
        builder.Property(o => o.PaidAtUtc).HasConversion(NullableUtc);
        builder.Property(o => o.PaymentId).HasMaxLength(100);

        // Calculated or in-memory only: not stored.
        builder.Ignore(o => o.Total);
        builder.Ignore(o => o.DomainEvents);

        // OrderLine is part of the aggregate, not an entity of its own: map it as an owned collection.
        builder.OwnsMany(o => o.Lines, lines =>
        {
            lines.ToTable("OrderLines");
            lines.WithOwner().HasForeignKey("OrderId");
            lines.Property<int>("Id");          // shadow key, invisible to the domain
            lines.HasKey("Id");
            lines.Property(l => l.ProductId).HasMaxLength(100).IsRequired();
            lines.Property(l => l.Quantity);
            lines.Property(l => l.UnitPrice);
            lines.Ignore(l => l.LineTotal);
        });

        // Read and write the private List<OrderLine> _lines field instead of the read-only property.
        builder.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
