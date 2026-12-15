using System.Text.Json;
using Aizen.Core.CQRS.Handler;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.Query.Assessment.GetAssessment;

public sealed class GetAssessmentQueryHandler : AizenQueryHandler<GetAssessmentQuery, GetAssessmentResponse>
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);

    private readonly IAgentRunRepository _runRepository;
    private readonly MarineIntelligenceDbContext _db;

    public GetAssessmentQueryHandler(IAgentRunRepository runRepository, MarineIntelligenceDbContext db)
    {
        _runRepository = runRepository;
        _db = db;
    }

    public override async Task<GetAssessmentResponse?> Handle(GetAssessmentQuery request, CancellationToken ct)
    {
        var run = await _runRepository.GetForOwnerAsync(request.RunId, request.OwnerUserId, ct);
        if (run is null) return null; // not found and not-owned are indistinguishable — controller returns 404.

        IReadOnlyList<string>? questions = null;
        if (run.Status == AgentRunStatus.AwaitingUserInput)
        {
            var input = await _db.AgentRunInputs.AsNoTracking()
                .FirstOrDefaultAsync(x => x.AgentRunId == request.RunId, ct);
            if (input?.ClarificationQuestionsJson is not null)
                questions = JsonSerializer.Deserialize<List<string>>(input.ClarificationQuestionsJson, WireOptions);
        }

        AssessmentResponseDto? assessmentDto = null;
        // mi/05: the proposal is reviewable (and editable) while AwaitingApproval, not only once Succeeded.
        if (run.Status is AgentRunStatus.AwaitingApproval or AgentRunStatus.Succeeded)
        {
            var assessment = await _db.Assessments.AsNoTracking()
                .FirstOrDefaultAsync(x => x.RunId == request.RunId, ct);
            if (assessment is not null)
            {
                var output = JsonSerializer.Deserialize<AssessmentOutput>(assessment.OutputJson, WireOptions);
                assessmentDto = new AssessmentResponseDto(
                    assessment.Id, assessment.Language, output?.Summary, output?.ServiceCategoryCode, output?.Urgency,
                    output?.Safety is { } safety ? new AssessmentSafetyDto(safety.Level, safety.Advice) : null,
                    output?.LikelyCauses?.Select(c => new LikelyCauseDto(c.Title, c.Likelihood, c.Evidence)).ToList(),
                    new ProposalDto(
                        assessment.Proposal.Title, assessment.Proposal.Description, assessment.Proposal.ServiceCategoryCode,
                        assessment.Proposal.Priority.ToString(), assessment.Proposal.LocationCityCode, assessment.Proposal.LocationMarinaName),
                    assessment.ProposalEditedByOwner, output?.Confidence,
                    assessment.ProposalVersion, assessment.ServiceRequestId, assessment.LastActionError);
            }
        }

        return new GetAssessmentResponse(
            run.Id, run.VesselId, run.CreatedAtUtc, run.Status.ToString(), questions, assessmentDto,
            run.FailureCode, run.ApprovalExpiresAt);
    }
}
