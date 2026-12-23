using Aizen.Modules.ServiceRequest.Abstraction.Constants;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

// Only used around top-level Create and Publish. The command decorator owns the transaction
// and rolls it back on a failed save. Neither path retries within the same transaction.
public sealed class WriteBoundary<T, TResult>(ServiceRequestDbContext db) : IPipelineBehavior<T,TResult>
    where T : notnull
{
    public async Task<TResult> Handle(T request, RequestHandlerDelegate<TResult> next, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var allowed = request switch
        {
            PublishServiceRequestCommand => true,
            CreateServiceRequestCommand create => !string.Equals(create.Request.ServiceCategoryCode?.Trim(),
                ServiceRequestServiceCategoryCodes.CargoDrySupply, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        if (!allowed || !db.Database.IsRelational() || !db.Database.AutoSavepointsEnabled ||
            db.Database.CurrentTransaction is not null || System.Transactions.Transaction.Current is not null ||
            db.Database.CreateExecutionStrategy().RetriesOnFailure)
            return await next(ct);

        db.Database.AutoSavepointsEnabled = false;
        try { return await next(ct); }
        finally { db.Database.AutoSavepointsEnabled = true; }
    }
}
