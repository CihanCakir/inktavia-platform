using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Modules.Trust.Repository;

public static class DependencyInjection
{
    public static IServiceCollection AddTrustRepository(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Register the module repositories here.
        return services;
    }
}
