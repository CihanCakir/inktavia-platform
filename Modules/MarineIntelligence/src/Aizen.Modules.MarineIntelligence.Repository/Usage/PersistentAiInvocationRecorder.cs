using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Usage;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Aizen.Modules.MarineIntelligence.Repository.Usage;

/// <summary>
/// Stores every model call in <c>marineintelligence.ai_invocations</c>. Each write uses its own scope and
/// <see cref="MarineIntelligenceDbContext"/>, outside the caller's unit of work, so a rolled-back business
/// transaction still keeps its ledger rows. Recording never fails the model call: errors are logged.
/// </summary>
[DocumentationInfo("Persistent AI invocation recorder", "Writes AI invocation records to the MarineIntelligence ledger table.")]
public sealed class PersistentAiInvocationRecorder : IAiInvocationRecorder
{
    private const string UniqueViolation = "23505";

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PersistentAiInvocationRecorder> _logger;

    public PersistentAiInvocationRecorder(IServiceScopeFactory scopes, ILogger<PersistentAiInvocationRecorder> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task RecordAsync(AiInvocationRecord record, CancellationToken cancellationToken)
    {
        try
        {
            var entity = AiInvocationEntity.Create(record);

            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MarineIntelligenceDbContext>();

            if (await db.AiInvocations.AsNoTracking().AnyAsync(x => x.InvocationId == record.Id, cancellationToken))
                return;

            db.AiInvocations.Add(entity);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            // A concurrent write of the same record won; nothing to do.
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("AI invocation {InvocationId} was not recorded: cancelled.", record?.Id);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "AI invocation {InvocationId} could not be recorded.", record?.Id);
        }
    }
}
