using Microsoft.Extensions.DependencyInjection;
using Payment.Application.Payments;

namespace Payment.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ProcessPaymentHandler>();
        services.AddScoped<GetPaymentHandler>();
        return services;
    }
}
