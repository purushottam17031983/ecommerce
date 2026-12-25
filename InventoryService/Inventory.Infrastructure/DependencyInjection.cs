using Azure.Messaging.ServiceBus;
using Inventory.Application.Abstractions;
using Inventory.Infrastructure.Messaging;
using Inventory.Infrastructure.Outbox;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Resilience;
using Polly.Registry;
using Inventory.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Wires every port to its adapter. This is the only place that knows about Azure.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IClock, SystemClock>();

        // Polly pipelines (retry + circuit breaker), tuned from the "Resilience" section.
        services.Configure<ResilienceOptions>(configuration.GetSection(ResilienceOptions.SectionName));
        services.AddResiliencePipelines();

        // Its own SQLite file: each microservice owns its data and never reads another service's database.
        var inventoryDb = configuration.GetConnectionString("InventoryDb") ?? "Data Source=inventory.db";
        services.AddDbContext<InventoryDbContext>(options => options.UseSqlite(inventoryDb));

        // All scoped, like the DbContext they share, so one request or message = one unit of work.
        // Each real adapter is wrapped by a decorator that adds retry + circuit breaker (see ResilientPersistence.cs).
        services.AddScoped<SqliteProductRepository>();
        services.AddScoped<SqliteStockReservationRepository>();
        services.AddScoped<IProductRepository>(sp => new ResilientProductRepository(
            sp.GetRequiredService<SqliteProductRepository>(), sp.GetRequiredService<ResiliencePipelineProvider<string>>()));
        services.AddScoped<IStockReservationRepository>(sp => new ResilientStockReservationRepository(
            sp.GetRequiredService<SqliteStockReservationRepository>(), sp.GetRequiredService<ResiliencePipelineProvider<string>>()));
        services.AddScoped<IUnitOfWork>(sp => new ResilientUnitOfWork(
            sp.GetRequiredService<InventoryDbContext>(), sp.GetRequiredService<ResiliencePipelineProvider<string>>()));

        // Outbox pattern: the Application's IEventPublisher only stores each event in the outbox table,
        // in the same transaction as the business data. OutboxDispatcher sends it later through the
        // IOutboxSender registered below (Service Bus, or just logging when no connection string is set).
        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.SectionName));
        services.AddScoped<IEventPublisher, OutboxEventPublisher>();
        services.AddScoped<OutboxMonitor>();
        services.AddHostedService<OutboxDispatcher>();

        var section = configuration.GetSection(ServiceBusOptions.SectionName);
        services.Configure<ServiceBusOptions>(section);

        var connectionString = section.GetValue<string>(nameof(ServiceBusOptions.ConnectionString));

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // No Service Bus configured: still run, but only log outgoing events and do not consume.
            services.AddSingleton<IOutboxSender, LoggingEventPublisher>();
            return services;
        }

        // One ServiceBusClient for the whole app: it owns the AMQP connection.
        // The SDK has its own low-level retry for each AMQP operation. Keep it short, because Polly
        // retries the whole send on top of it; otherwise the two multiply into very long waits.
        services.AddSingleton(_ => new ServiceBusClient(connectionString, new ServiceBusClientOptions
        {
            RetryOptions = new ServiceBusRetryOptions
            {
                Mode = ServiceBusRetryMode.Exponential,
                MaxRetries = 2,
                Delay = TimeSpan.FromMilliseconds(500),
                MaxDelay = TimeSpan.FromSeconds(5),
                TryTimeout = TimeSpan.FromSeconds(15)
            }
        }));
        services.AddSingleton<IOutboxSender, ServiceBusEventPublisher>();
        services.AddSingleton<DeadLetterQueueService>();
        services.AddHostedService<OrderPlacedConsumer>();

        return services;
    }
}
