namespace Inventory.Domain.Reservations;

public enum ReservationStatus
{
    /// <summary>Every line of the order was reserved.</summary>
    Reserved = 1,

    /// <summary>Nothing was reserved, because at least one line could not be.</summary>
    Rejected = 2
}
