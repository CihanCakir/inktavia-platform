using System.Text.Json;
using Aizen.Core.CQRS.Handler;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.EditProposal;

public sealed class EditProposalCommandHandler : AizenCommandHandler<EditProposalCommand, EditProposalResponse>
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);

    private readonly IAgentRunRepository _runRepository;
    private readonly MarineIntelligenceDbContext _db;
    private readonly TimeProvider _timeProvider;

    public EditProposalCommandHandler(IAgentRunRepository runRepository, MarineIntelligenceDbContext db, TimeProvider timeProvider)
    {
        _runRepository = runRepository;
        _db = db;
        _timeProvider = timeProvider;
    }

    public override async Task<EditProposalResponse?> Handle(EditProposalCommand request, CancellationToken ct)
    {
        var run = await _runRepository.GetForOwnerAsync(request.RunId, request.OwnerUserId, ct);
        if (run is null) return null; // not found and not-owned are indistinguishable — controller returns 404.

        // mi/05 decision 1/2: editable only while AwaitingApproval — a succeeded run's proposal was already
        // acted on (or the SR already exists) and can no longer change.
        if (run.Status != AgentRunStatus.AwaitingApproval)
            throw new InvalidAssessmentRunStateException(
                $"Run {request.RunId} has no editable proposal (status: {run.Status}).", "run-not-awaiting-approval");

        var assessment = await _db.Assessments.FirstOrDefaultAsync(x => x.RunId == request.RunId, ct)
            ?? throw new InvalidOperationException($"Run {request.RunId} has no assessment row.");

        // mi/05 decision 2: frozen once a grant locks it (Active, or Consumed and not yet known to have failed).
        var lockingGrant = await _db.ApprovalGrants
            .Where(x => x.RunId == request.RunId)
            .OrderByDescending(x => x.Id)
            .FirstOrDefaultAsync(ct);
        if (lockingGrant is not null && lockingGrant.LocksProposal)
            throw new InvalidAssessmentRunStateException(
                $"Run {request.RunId}'s proposal is locked by a pending or successful approval.", "proposal-locked");

        var currentProposalJson = JsonSerializer.Serialize(new
        {
            assessment.Proposal.Title,
            assessment.Proposal.Description,
            assessment.Proposal.ServiceCategoryCode,
            Priority = assessment.Proposal.Priority.ToString(),
            assessment.Proposal.LocationCityCode,
            assessment.Proposal.LocationMarinaName,
        }, WireOptions);

        var priority = Enum.Parse<AssessmentPriority>(request.Priority);
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        assessment.EditProposal(
            request.Title, request.Description, request.ServiceCategoryCode, priority,
            request.LocationCityCode, request.LocationMarinaName, currentProposalJson, utcNow);

        var example = await _db.AssessmentExamples.FirstOrDefaultAsync(x => x.AssessmentId == assessment.Id, ct);
        if (example is not null)
        {
            var editedProposalJson = JsonSerializer.Serialize(new
            {
                request.Title, request.Description, request.ServiceCategoryCode,
                request.Priority, request.LocationCityCode, request.LocationMarinaName,
            }, WireOptions);
            example.SetOwnerEditedProposal(editedProposalJson);
        }

        return new EditProposalResponse(run.Id);
    }
}
