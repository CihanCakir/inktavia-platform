using Aizen.Core.AI.Abstraction.Privacy;
using Aizen.Core.CQRS.Handler;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.StartAssessment;

public sealed class StartAssessmentCommandHandler : AizenCommandHandler<StartAssessmentCommand, StartAssessmentResponse>
{
    /// <summary>Decision 10 placeholder: the language was not given by the caller — corrected to the model's own
    /// reported language as soon as the first valid output comes back.</summary>
    private const string AutoLanguage = "auto";

    private readonly IAgentRunRepository _runRepository;
    private readonly MarineIntelligenceDbContext _db;
    private readonly ISensitiveDataRedactor _redactor;
    private readonly IAssessmentRunQueue _queue;
    private readonly IOptions<AssessmentOptions> _options;

    public StartAssessmentCommandHandler(
        IAgentRunRepository runRepository, MarineIntelligenceDbContext db, ISensitiveDataRedactor redactor,
        IAssessmentRunQueue queue, IOptions<AssessmentOptions> options)
    {
        _runRepository = runRepository;
        _db = db;
        _redactor = redactor;
        _queue = queue;
        _options = options;
    }

    public override async Task<StartAssessmentResponse?> Handle(StartAssessmentCommand request, CancellationToken ct)
    {
        // Decision 8 — redacted before storage; raw owner text is never persisted or logged.
        var problemTextRedacted = _redactor.Redact(request.ProblemText).Text;

        var run = AgentRunEntity.Create(request.OwnerUserId, request.VesselId, _options.Value.MaxSteps);
        await _runRepository.AddAsync(run, ct);
        await _db.SaveChangesAsync(ct); // flush now so run.Id is assigned before the input row references it.

        var input = AgentRunInputEntity.Create(run.Id, request.Language ?? AutoLanguage, problemTextRedacted);
        await _db.AgentRunInputs.AddAsync(input, ct);

        _queue.Enqueue(run.Id);

        return new StartAssessmentResponse(run.Id);
    }
}
