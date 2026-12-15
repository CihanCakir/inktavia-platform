namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>bff-marine-mobile/01 decision 7 — resolves a SERVICE_PROVIDER_CATEGORY code to a display name in
/// the caller's language, cached 1h; on any failure returns the code itself as the name (never blocks the
/// assessment response on a ReferenceData hiccup).</summary>
public interface IMobileAiCategoryNameResolver
{
    Task<string> ResolveAsync(string categoryCode, string? language, CancellationToken ct);
}
