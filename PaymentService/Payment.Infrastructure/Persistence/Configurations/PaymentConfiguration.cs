using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PaymentEntity = Payment.Domain.Payments.Payment;

namespace Payment.Infrastructure.Persistence.Configurations;

/// <summary>Maps the Payment aggregate to a table without changing the domain model.</summary>
internal sealed class PaymentConfiguration : IEntityTypeConfiguration<PaymentEntity>
{
    // SQLite stores dates as text without a time zone. Mark them as UTC again when reading.
    private static readonly ValueConverter<DateTime, DateTime> Utc =
        new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, DateTime?> NullableUtc =
        new(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    public void Configure(EntityTypeBuilder<PaymentEntity> builder)
    {
        builder.ToTable("Payments");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        // One payment per order. This also protects against two copies of the same
        // OrderPlaced message being processed at the same time.
        builder.HasIndex(p => p.OrderId).IsUnique();

        builder.Property(p => p.CustomerId).HasMaxLength(100).IsRequired();
        builder.Property(p => p.Amount);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20); // readable in the DB
        builder.Property(p => p.CreatedAtUtc).HasConversion(Utc).IsRequired();
        builder.Property(p => p.ProcessedAtUtc).HasConversion(NullableUtc);
        builder.Property(p => p.TransactionReference).HasMaxLength(100);
        builder.Property(p => p.FailureReason).HasMaxLength(500);

        builder.Ignore(p => p.DomainEvents); // in-memory only
    }
}
