namespace Order.Domain.Common;

/// <summary>Thrown when a business rule is broken (for example, an order with no lines).</summary>
public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
}
