using Inventory.Domain.Common;

namespace Inventory.Domain.Reservations;

/// <summary>One product and quantity inside a reservation. Lives only inside the StockReservation aggregate.</summary>
public sealed class ReservationLine
{
    public ReservationLine(string productId, int quantity)
    {
        if (string.IsNullOrWhiteSpace(productId))
            throw new DomainException("Product id is required.");
        if (quantity <= 0)
            throw new DomainException("Quantity must be greater than zero.");

        ProductId = productId.Trim();
        Quantity = quantity;
    }

    public string ProductId { get; }
    public int Quantity { get; }
}
