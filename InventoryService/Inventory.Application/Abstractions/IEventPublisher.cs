using Inventory.Application.IntegrationEvents;

namespace Inventory.Application.Abstractions;

/// <summary>
/// Port: publish an integration event to other services.
/// The application does not know it is Azure Service Bus behind this interface.
///
/// Outbox pattern: the event is NOT sent immediately. It is stored with the business data and
/// committed by the NEXT save (repository Add/Update or unit of work). So a use case must call
/// PublishAsync BEFORE it saves. A background dispatcher sends the stored event afterwards.
/// </summary>
public interface IEventPublisher
{
    Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
