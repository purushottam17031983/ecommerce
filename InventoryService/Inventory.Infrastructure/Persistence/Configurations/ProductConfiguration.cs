using Inventory.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps the Product aggregate to a table without changing the domain model.</summary>
internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasMaxLength(100).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.QuantityOnHand);
        builder.Property(p => p.QuantityReserved);

        // Optimistic concurrency: UPDATE ... WHERE Id = @id AND Version = @originalVersion.
        // If another request changed the stock first, EF throws DbUpdateConcurrencyException.
        builder.Property(p => p.Version).IsConcurrencyToken();

        // Calculated or in-memory only: not stored.
        builder.Ignore(p => p.QuantityAvailable);
        builder.Ignore(p => p.DomainEvents);

        // Starter stock, so the Order service's sample request (book-ddd, pen) can be reserved straight away.
        builder.HasData(
            new { Id = "book-ddd", Name = "Domain-Driven Design (book)", QuantityOnHand = 10, QuantityReserved = 0, Version = 0 },
            new { Id = "pen", Name = "Blue pen", QuantityOnHand = 100, QuantityReserved = 0, Version = 0 },
            new { Id = "notebook", Name = "A5 notebook", QuantityOnHand = 25, QuantityReserved = 0, Version = 0 });
    }
}
