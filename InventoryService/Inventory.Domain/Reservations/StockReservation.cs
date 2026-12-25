using Inventory.Domain.Common;
using Inventory.Domain.Products;
using Inventory.Domain.Reservations.Events;

namespace Inventory.Domain.Reservations;

/// <summary>
/// The StockReservation aggregate root: the answer to "can we ship this order?".
/// There is exactly one per order. It is all or nothing: either every line is reserved,
/// or none is and the reservation is Rejected with a reason.
/// </summary>
public sealed class StockReservation : AggregateRoot
{
    private readonly List<ReservationLine> _lines = new();

    private StockReservation(Guid id, Guid orderId, DateTime createdAtUtc)
    {
        Id = id;
        OrderId = orderId;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; }
    public Guid OrderId { get; }
    public DateTime CreatedAtUtc { get; }
    public ReservationStatus Status { get; private set; }
    public string? FailureReason { get; private set; }
    public IReadOnlyCollection<ReservationLine> Lines => _lines.AsReadOnly();

    /// <summary>
    /// Reserve stock for an order. <paramref name="products"/> holds the products the lines refer to
    /// (keyed by product id); a missing key means the product does not exist.
    /// Changes several Product aggregates in one step: fine here because they are saved in one
    /// database transaction (see "Aggregate boundaries" in the README).
    /// </summary>
    public static StockReservation Create(
        Guid orderId,
        IEnumerable<ReservationLine> lines,
        IReadOnlyDictionary<string, Product> products,
        DateTime nowUtc)
    {
        if (orderId == Guid.Empty)
            throw new DomainException("Order id is required.");

        var reservation = new StockReservation(Guid.NewGuid(), orderId, nowUtc);

        // The same product can appear on two order lines: treat them as one.
        reservation._lines.AddRange(lines
            .GroupBy(l => l.ProductId, StringComparer.Ordinal)
            .Select(g => new ReservationLine(g.Key, g.Sum(l => l.Quantity))));

        var problem = reservation.FindProblem(products);
        if (problem is not null)
        {
            reservation.Status = ReservationStatus.Rejected;
            reservation.FailureReason = problem;
            reservation.Raise(new StockReservationFailed(reservation.Id, orderId, problem, nowUtc));
            return reservation;
        }

        foreach (var line in reservation._lines)
            products[line.ProductId].Reserve(line.Quantity);

        reservation.Status = ReservationStatus.Reserved;
        reservation.Raise(new StockReserved(reservation.Id, orderId, reservation._lines.ToList(), nowUtc));
        return reservation;
    }

    /// <summary>Checks every line first, so we never reserve half an order.</summary>
    private string? FindProblem(IReadOnlyDictionary<string, Product> products)
    {
        if (_lines.Count == 0)
            return "The order has no lines to reserve.";

        foreach (var line in _lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
                return $"Unknown product '{line.ProductId}'.";
            if (!product.CanReserve(line.Quantity))
                return $"Not enough stock for '{line.ProductId}': requested {line.Quantity}, available {product.QuantityAvailable}.";
        }

        return null;
    }
}
