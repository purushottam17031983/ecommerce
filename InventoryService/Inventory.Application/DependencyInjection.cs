using Inventory.Application.Products;
using Inventory.Application.Reservations;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<CreateProductHandler>();
        services.AddScoped<RestockProductHandler>();
        services.AddScoped<GetProductsHandler>();
        services.AddScoped<ReserveStockHandler>();
        services.AddScoped<GetReservationHandler>();
        return services;
    }
}
