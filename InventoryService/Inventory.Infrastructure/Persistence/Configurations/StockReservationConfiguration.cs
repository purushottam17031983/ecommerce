using Inventory.Domain.Reservations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Inventory.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the StockReservation aggregate to tables without changing the domain model.
/// EF Core uses the private constructor and backing fields, so the domain keeps its encapsulation.
/// </summary>
internal sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    // SQLite stores dates as text without a time zone. Mark them as UTC again when reading.
    private static readonly ValueConverter<DateTime, DateTime> Utc =
        new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    public void Configure(EntityTypeBuilder<StockReservation> builder)
    {
        builder.ToTable("StockReservations");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        // One reservation per order. This also protects against two copies of the same
        // OrderPlaced message being processed at the same time.
        builder.HasIndex(r => r.OrderId).IsUnique();

        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20); // readable in the DB
        builder.Property(r => r.FailureReason).HasMaxLength(500);
        builder.Property(r => r.CreatedAtUtc).HasConversion(Utc).IsRequired();

        builder.Ignore(r => r.DomainEvents); // in-memory only

        // ReservationLine is part of the aggregate, not an entity of its own: map it as an owned collection.
        builder.OwnsMany(r => r.Lines, lines =>
        {
            lines.ToTable("StockReservationLines");
            lines.WithOwner().HasForeignKey("ReservationId");
            lines.Property<int>("Id");          // shadow key, invisible to the domain
            lines.HasKey("Id");
            lines.Property(l => l.ProductId).HasMaxLength(100).IsRequired();
            lines.Property(l => l.Quantity);
        });

        // Read and write the private List<ReservationLine> _lines field instead of the read-only property.
        builder.Navigation(r => r.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
