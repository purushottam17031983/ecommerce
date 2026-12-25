using Inventory.Application.Abstractions;

namespace Inventory.Application.Reservations;

/// <summary>Query: the reservation made for an order.</summary>
public sealed class GetReservationHandler
{
    private readonly IStockReservationRepository _reservations;

    public GetReservationHandler(IStockReservationRepository reservations) => _reservations = reservations;

    public async Task<ReservationDto?> HandleByOrderAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var reservation = await _reservations.GetByOrderIdAsync(orderId, cancellationToken);
        return reservation is null ? null : ReservationDto.From(reservation);
    }
}
