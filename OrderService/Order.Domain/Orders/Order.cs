using Order.Domain.Common;
using Order.Domain.Orders.Events;

namespace Order.Domain.Orders;

/// <summary>
/// The Order aggregate root. All changes to an order go through its methods,
/// so the business rules live here and nowhere else.
/// </summary>
public sealed class Order : AggregateRoot
{
    private readonly List<OrderLine> _lines = new();

    private Order(Guid id, string customerId, DateTime createdAtUtc)
    {
        Id = id;
        CustomerId = customerId;
        CreatedAtUtc = createdAtUtc;
        Status = OrderStatus.Placed;
    }

    public Guid Id { get; }
    public string CustomerId { get; }
    public DateTime CreatedAtUtc { get; }
    public OrderStatus Status { get; private set; }
    public DateTime? PaidAtUtc { get; private set; }
    public string? PaymentId { get; private set; }

    public IReadOnlyCollection<OrderLine> Lines => _lines.AsReadOnly();
    public decimal Total => _lines.Sum(l => l.LineTotal);

    /// <summary>Factory method: the only way to create a valid order.</summary>
    public static Order Place(string customerId, IEnumerable<OrderLine> lines, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(customerId))
            throw new DomainException("Customer id is required.");

        var order = new Order(Guid.NewGuid(), customerId, nowUtc);
        order._lines.AddRange(lines);

        if (order._lines.Count == 0)
            throw new DomainException("An order must have at least one line.");

        order.Raise(new OrderPlaced(order.Id, order.CustomerId, order.Total, nowUtc));
        return order;
    }

    /// <summary>
    /// Marks the order as paid. Calling it twice with the same payment is harmless,
    /// which matters because Service Bus delivers messages "at least once".
    /// </summary>
    public void MarkAsPaid(string paymentId, decimal amount, DateTime nowUtc)
    {
        if (Status == OrderStatus.Paid && PaymentId == paymentId)
            return; // duplicate message: already handled

        if (Status != OrderStatus.Placed)
            throw new DomainException($"Order {Id} cannot be paid because it is {Status}.");
        if (amount != Total)
            throw new DomainException($"Paid amount {amount} does not match order total {Total}.");

        Status = OrderStatus.Paid;
        PaymentId = paymentId;
        PaidAtUtc = nowUtc;

        Raise(new OrderPaid(Id, paymentId, nowUtc));
    }
}
