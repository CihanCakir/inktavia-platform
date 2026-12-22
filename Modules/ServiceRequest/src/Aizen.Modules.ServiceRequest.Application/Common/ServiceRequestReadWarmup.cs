using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.ServiceRequest.Application.Common;

public static class ServiceRequestReadWarmup
{
    public static async Task RunAsync(IServiceScopeFactory scopes, ILogger logger, CancellationToken deadline)
    {
        // Keep the original detail read first. Publish and Cancel use a separate tracked query.
        const long nonGeneratedId = -1L;
        await Prime("detail", r => r.GetByIdWithDetailsAsync(nonGeneratedId, deadline));
        await Prime("lookup", r => r.GetByIdAsync(nonGeneratedId, deadline));

        async Task Prime(string name, Func<IServiceRequestRepository, Task> read)
        {
            deadline.ThrowIfCancellationRequested();
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await read(scope.ServiceProvider.GetRequiredService<IServiceRequestRepository>());
            }
            catch (Exception ex) when (!deadline.IsCancellationRequested)
            {
                logger.LogWarning("ServiceRequest warm-up skipped {Query} ({Reason})", name, ex.GetType().Name);
            }
        }
    }
}
