using Azure.Messaging.ServiceBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Order.Application.Abstractions;
using Order.Infrastructure.Messaging;
using Order.Infrastructure.Outbox;
using Order.Infrastructure.Persistence;
using Order.Infrastructure.Resilience;
using Order.Infrastructure.Time;

namespace Order.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Wires every port to its adapter. This is the only place that knows about Azure.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IClock, SystemClock>();

        // Polly pipelines (retry + circuit breaker), tuned from the "Resilience" section.
        services.Configure<ResilienceOptions>(configuration.GetSection(ResilienceOptions.SectionName));
        services.AddResiliencePipelines();

        // SQLite file database. The connection string lives in configuration ("ConnectionStrings:OrdersDb").
        var ordersDb = configuration.GetConnectionString("OrdersDb") ?? "Data Source=orders.db";
        services.AddDbContext<OrderDbContext>(options => options.UseSqlite(ordersDb));
        // The real repository, wrapped by a decorator that adds retry + circuit breaker. Both scoped, like the DbContext.
        services.AddScoped<SqliteOrderRepository>();
        services.AddScoped<IOrderRepository>(sp => new ResilientOrderRepository(
            sp.GetRequiredService<SqliteOrderRepository>(),
            sp.GetRequiredService<Polly.Registry.ResiliencePipelineProvider<string>>()));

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
        services.AddHostedService<PaymentCompletedConsumer>();

        return services;
    }
}
