namespace Payment.Domain.Common;

/// <summary>Thrown when a business rule is broken (for example, a negative amount).</summary>
public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
}
