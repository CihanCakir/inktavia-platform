using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Modules.Trust.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddTrustApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // CQRS handlers and validators are discovered by the starter.
        // Register the module application services here.
        return services;
    }
}
