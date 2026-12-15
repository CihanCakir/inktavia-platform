namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>
/// bff-marine-mobile/01 investigate step 1: this BFF's existing business-error convention
/// (<c>AizenBusinessException</c>) always collapses to HTTP 400 via the global exception middleware — there is
/// no BFF-level way to surface a real 404/409/429 with a coded body. This feature needs real status codes (the
/// MI module itself already returns raw 404/409; decision 4's rate limit needs a real 429), so its controllers
/// catch this one exception type and map it directly via <c>StatusCode(...)</c>, mirroring the only existing
/// real-status-code precedent in this codebase (AdminPanel's <c>CargoDryController</c>) plus MI's own
/// <c>Conflict(new{code,message})</c> shape — rather than inventing a second generic-exception convention.
/// </summary>
public sealed class MobileAiAssessmentException : Exception
{
    public int HttpStatusCode { get; }
    public string Code { get; }

    public MobileAiAssessmentException(int httpStatusCode, string code, string message) : base(message)
    {
        HttpStatusCode = httpStatusCode;
        Code = code;
    }
}
