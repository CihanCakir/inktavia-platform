using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Application.Assessment;

/// <summary>
/// The final model message's structured content (decision 5), parsed strictly and validated server-side
/// regardless of whether the provider also honored <c>ChatResponseFormat.ForJsonSchema</c>. camelCase on the
/// wire. The model never chooses the vessel, the owner, coordinates or anything financial — none of those are
/// fields here.
/// </summary>
public sealed record AssessmentOutput(
    string Language,                          // tr | en | ar
    string Status,                            // "assessment" | "needs-clarification"
    IReadOnlyList<string>? Questions,         // 1-3 when needs-clarification, else null
    string? Summary,                          // <= 400 chars
    string? ServiceCategoryCode,              // closed list (decision 6)
    string? Urgency,                          // Low | Normal | High | Urgent | Emergency
    AssessmentSafety? Safety,                 // level: none | caution | danger; advice <= 300 chars
    IReadOnlyList<LikelyCause>? LikelyCauses, // <= 5
    ProposalOutput? Proposal,                 // title <= 120, description <= 2000
    double? Confidence);                      // 0..1

public sealed record AssessmentSafety(string Level, string? Advice);

public sealed record LikelyCause(string Title, string Likelihood, IReadOnlyList<string> Evidence);

/// <summary>Mirrors <c>AssessmentProposal</c> — the fields the owner controls, nothing financial or coordinate.</summary>
public sealed record ProposalOutput(
    string Title,
    string? Description,
    string ServiceCategoryCode,
    string Priority,                          // Low | Normal | High | Urgent | Emergency
    string? LocationCityCode,
    string? LocationMarinaName);

public static class AssessmentOutputStatus
{
    public const string Assessment = "assessment";
    public const string NeedsClarification = "needs-clarification";
}

public static class AssessmentSafetyLevelCode
{
    public const string None = "none";
    public const string Caution = "caution";
    public const string Danger = "danger";
}

/// <summary>The fixed evidence-reference vocabulary (decision 5's "unknown references → invalid output"). The
/// <c>engine[n]</c> form is a pattern, not a literal entry — see <see cref="EngineEvidencePattern"/>.</summary>
public static class AssessmentEvidenceReferences
{
    public static readonly IReadOnlySet<string> Fixed = new HashSet<string>(StringComparer.Ordinal)
    {
        "owner_text", "clarification", "vessel.type", "vessel.hull", "vessel.year",
    };

    private static readonly System.Text.RegularExpressions.Regex EngineEvidencePattern =
        new(@"^engine\[\d+\]$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static bool IsValid(string reference) => Fixed.Contains(reference) || EngineEvidencePattern.IsMatch(reference);
}

public static class AssessmentLanguages
{
    public static readonly IReadOnlySet<string> Supported = new HashSet<string>(StringComparer.Ordinal) { "tr", "en", "ar" };
}

internal static class AssessmentPriorityCodes
{
    public static readonly IReadOnlyDictionary<string, AssessmentPriority> ByName =
        System.Enum.GetValues<AssessmentPriority>().ToDictionary(p => p.ToString(), p => p, StringComparer.Ordinal);
}
