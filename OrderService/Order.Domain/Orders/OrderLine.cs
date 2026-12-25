using Order.Domain.Common;

namespace Order.Domain.Orders;

/// <summary>A single product line inside an order. Lives only inside the Order aggregate.</summary>
public sealed class OrderLine
{
    public OrderLine(string productId, int quantity, decimal unitPrice)
    {
        if (string.IsNullOrWhiteSpace(productId))
            throw new DomainException("Product id is required.");
        if (quantity <= 0)
            throw new DomainException("Quantity must be greater than zero.");
        if (unitPrice < 0)
            throw new DomainException("Unit price cannot be negative.");

        ProductId = productId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    public string ProductId { get; }
    public int Quantity { get; }
    public decimal UnitPrice { get; }
    public decimal LineTotal => Quantity * UnitPrice;
}
