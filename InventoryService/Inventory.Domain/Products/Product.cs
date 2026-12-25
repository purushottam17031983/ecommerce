using Inventory.Domain.Common;

namespace Inventory.Domain.Products;

/// <summary>
/// The Product aggregate root: how many units of one product we have, and how many are promised to orders.
/// The id is the product id (SKU) the Order service uses in its order lines, e.g. "book-ddd".
/// </summary>
public sealed class Product : AggregateRoot
{
    private Product(string id, string name, int quantityOnHand)
    {
        Id = id;
        Name = name;
        QuantityOnHand = quantityOnHand;
    }

    public string Id { get; }
    public string Name { get; private set; }

    /// <summary>Units physically in the warehouse.</summary>
    public int QuantityOnHand { get; private set; }

    /// <summary>Units promised to orders but not shipped yet.</summary>
    public int QuantityReserved { get; private set; }

    /// <summary>What can still be sold.</summary>
    public int QuantityAvailable => QuantityOnHand - QuantityReserved;

    /// <summary>
    /// Bumped on every stock change. EF Core uses it as a concurrency token, so two requests that
    /// read the same stock level cannot both reserve the last unit.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>Factory method: the only way to create a valid product.</summary>
    public static Product Create(string id, string name, int initialQuantity)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new DomainException("Product id is required.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Product name is required.");
        if (initialQuantity < 0)
            throw new DomainException("Initial quantity cannot be negative.");

        return new Product(id.Trim(), name.Trim(), initialQuantity);
    }

    public bool CanReserve(int quantity) => quantity > 0 && quantity <= QuantityAvailable;

    /// <summary>Goods arrived: more units on hand.</summary>
    public void Restock(int quantity)
    {
        if (quantity <= 0)
            throw new DomainException("Restock quantity must be greater than zero.");

        QuantityOnHand += quantity;
        Version++;
    }

    /// <summary>Promise units to an order. They stay on hand but can no longer be sold to someone else.</summary>
    public void Reserve(int quantity)
    {
        if (quantity <= 0)
            throw new DomainException("Reserved quantity must be greater than zero.");
        if (quantity > QuantityAvailable)
            throw new DomainException($"Not enough stock for {Id}: requested {quantity}, available {QuantityAvailable}.");

        QuantityReserved += quantity;
        Version++;
    }
}
