namespace Aizen.Modules.MarineIntelligence.Application.Assessment;

/// <summary>Bound from <c>MarineIntelligence:Assessment</c> (decision 4).</summary>
public sealed class AssessmentOptions
{
    public const string SectionName = "MarineIntelligence:Assessment";

    public int MaxSteps { get; set; } = 6;
    public TimeSpan Deadline { get; set; } = TimeSpan.FromMinutes(3);
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>marine-intelligence/05, decision 5: categories removed from the catalog the prompt and
    /// validator use — no money ever flows through the agent. A code outside this set may still exist in
    /// ReferenceData; it is simply never offered to, or accepted from, the model.</summary>
    public string[] ExcludedCategories { get; set; } = { "CARGODRY_SUPPLY" };
}
