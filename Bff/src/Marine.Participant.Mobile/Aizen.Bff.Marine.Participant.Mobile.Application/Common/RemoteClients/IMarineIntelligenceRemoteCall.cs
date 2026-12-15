using Aizen.Core.RemoteCall.Abstraction;
using Refit;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;

/// <summary>
/// BFF → MarineIntelligence owner endpoints (mi/04 + mi/05, `api/v1/marineintelligence/owner`). Unlike every
/// other remote client here, MI's controller returns raw <c>IActionResult</c> (<c>Accepted(new{runId})</c>,
/// <c>NotFound()</c>, <c>Conflict(new{code,message})</c>) rather than the <c>AizenApiResponse&lt;T&gt;</c>
/// envelope every other module uses — so every method binds <see cref="ApiResponse{T}"/> directly to read the
/// real status code instead of trusting an always-200 body (bff-marine-mobile/01 investigate step 2; the
/// same shared Refit plumbing already supports this, see MI's own IMarineIntelligenceServiceRequestRemoteCall).
/// </summary>
public interface IMarineIntelligenceRemoteCall : IAizenRemoteCall
{
    [AizenRemoteCallPost("/api/v1/marineintelligence/owner/assessments")]
    Task<ApiResponse<MiRunRefDto>> StartAssessment([AizenRemoteCallBody] MiStartAssessmentRemoteRequest request);

    [AizenRemoteCallGet("/api/v1/marineintelligence/owner/assessments/{runId}")]
    Task<ApiResponse<MiGetAssessmentResponseDto>> GetAssessment(long runId);

    [AizenRemoteCallPost("/api/v1/marineintelligence/owner/assessments/{runId}/answers")]
    Task<ApiResponse<MiRunRefDto>> AnswerClarification(
        long runId, [AizenRemoteCallBody] MiAnswerClarificationRemoteRequest request);

    [AizenRemoteCallPut("/api/v1/marineintelligence/owner/assessments/{runId}/proposal")]
    Task<ApiResponse<MiRunRefDto>> EditProposal(long runId, [AizenRemoteCallBody] MiEditProposalRemoteRequest request);

    [AizenRemoteCallPost("/api/v1/marineintelligence/owner/assessments/{runId}/approve")]
    Task<ApiResponse<MiRunRefDto>> ApproveProposal(
        long runId, [AizenRemoteCallBody] MiApproveProposalRemoteRequest request);

    [AizenRemoteCallPost("/api/v1/marineintelligence/owner/assessments/{runId}/reject")]
    Task<ApiResponse<MiRunRefDto>> RejectProposal(long runId);

    [AizenRemoteCallGet("/api/v1/marineintelligence/owner/ai-consent")]
    Task<ApiResponse<MiGetAiConsentResponseDto>> GetAiConsent();

    [AizenRemoteCallPut("/api/v1/marineintelligence/owner/ai-consent")]
    Task<ApiResponse<MiSetAiConsentResponseDto>> SetAiConsent([AizenRemoteCallBody] MiSetAiConsentRemoteRequest request);
}
