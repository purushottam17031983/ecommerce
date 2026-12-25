using Inventory.Application.Abstractions;
using Inventory.Application.IntegrationEvents;
using Inventory.Domain.Reservations;
using Inventory.Domain.Reservations.Events;

namespace Inventory.Application.Reservations;

public sealed record ReserveStockCommand(Guid OrderId, IReadOnlyList<ReservationLineDto> Lines);

public sealed record ReserveStockResult(Guid ReservationId, ReservationStatus Status, string? FailureReason);

/// <summary>
/// Use case: called by the OrderPlaced consumer to set stock aside for an order.
/// 1. If the order already has a reservation (duplicate message), answer with the same outcome again.
/// 2. Load the products, let the StockReservation aggregate reserve all lines or none.
/// 3. Publish StockReserved or StockReservationFailed (this only queues it in the outbox).
/// 4. Save the reservation, the product stock levels and the queued event in one transaction.
/// </summary>
public sealed class ReserveStockHandler
{
    private readonly IProductRepository _products;
    private readonly IStockReservationRepository _reservations;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IEventPublisher _publisher;
    private readonly IClock _clock;

    public ReserveStockHandler(
        IProductRepository products,
        IStockReservationRepository reservations,
        IUnitOfWork unitOfWork,
        IEventPublisher publisher,
        IClock clock)
    {
        _products = products;
        _reservations = reservations;
        _unitOfWork = unitOfWork;
        _publisher = publisher;
        _clock = clock;
    }

    public async Task<ReserveStockResult> HandleAsync(ReserveStockCommand command, CancellationToken cancellationToken)
    {
        // Service Bus delivers "at least once", so the same OrderPlaced can arrive twice.
        var existing = await _reservations.GetByOrderIdAsync(command.OrderId, cancellationToken);
        if (existing is not null)
        {
            // Never reserve twice. Publish the outcome again to be safe; the save stores the queued event.
            await PublishOutcomeAsync(existing, Guid.NewGuid(), _clock.UtcNow, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return new ReserveStockResult(existing.Id, existing.Status, existing.FailureReason);
        }

        var lines = command.Lines.Select(l => new ReservationLine(l.ProductId, l.Quantity)).ToList();
        var products = await _products.GetByIdsAsync(lines.Select(l => l.ProductId).Distinct(), cancellationToken);

        var reservation = StockReservation.Create(command.OrderId, lines, products, _clock.UtcNow);

        _reservations.Add(reservation);

        // Translate domain events into public integration events. With the Outbox pattern this only
        // queues the event; the save below stores it in the same transaction as the reservation.
        foreach (var domainEvent in reservation.DomainEvents)
        {
            if (domainEvent is StockReserved or StockReservationFailed)
                await PublishOutcomeAsync(reservation, domainEvent.EventId, domainEvent.OccurredOnUtc, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken); // reservation + products + outbox message, one transaction

        reservation.ClearDomainEvents();
        return new ReserveStockResult(reservation.Id, reservation.Status, reservation.FailureReason);
    }

    private Task PublishOutcomeAsync(StockReservation reservation, Guid eventId, DateTime occurredOnUtc, CancellationToken cancellationToken)
    {
        IIntegrationEvent integrationEvent = reservation.Status == ReservationStatus.Reserved
            ? new StockReservedIntegrationEvent(eventId, occurredOnUtc, reservation.OrderId, reservation.Id,
                reservation.Lines.Select(l => new ReservedLine(l.ProductId, l.Quantity)).ToList())
            : new StockReservationFailedIntegrationEvent(eventId, occurredOnUtc, reservation.OrderId, reservation.Id,
                reservation.FailureReason ?? "Unknown reason");

        return _publisher.PublishAsync(integrationEvent, cancellationToken);
    }
}
