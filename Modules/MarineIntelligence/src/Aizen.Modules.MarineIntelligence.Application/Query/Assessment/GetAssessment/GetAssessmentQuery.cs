using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Query.Assessment.GetAssessment;

public sealed class GetAssessmentQuery : AizenQuery<GetAssessmentResponse>
{
    public long OwnerUserId { get; }
    public long RunId { get; }

    public GetAssessmentQuery(long ownerUserId, long runId)
    {
        OwnerUserId = ownerUserId;
        RunId = runId;
    }
}
