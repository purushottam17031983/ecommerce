using Microsoft.Extensions.DependencyInjection;
using Order.Application.Orders;

namespace Order.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<PlaceOrderHandler>();
        services.AddScoped<MarkOrderPaidHandler>();
        services.AddScoped<GetOrderHandler>();
        return services;
    }
}
