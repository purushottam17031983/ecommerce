using Inventory.Domain.Reservations;

namespace Inventory.Application.Reservations;

public sealed record ReservationLineDto(string ProductId, int Quantity);

public sealed record ReservationDto(
    Guid Id,
    Guid OrderId,
    string Status,
    string? FailureReason,
    DateTime CreatedAtUtc,
    IReadOnlyList<ReservationLineDto> Lines)
{
    public static ReservationDto From(StockReservation reservation) => new(
        reservation.Id,
        reservation.OrderId,
        reservation.Status.ToString(),
        reservation.FailureReason,
        reservation.CreatedAtUtc,
        reservation.Lines.Select(l => new ReservationLineDto(l.ProductId, l.Quantity)).ToList());
}
