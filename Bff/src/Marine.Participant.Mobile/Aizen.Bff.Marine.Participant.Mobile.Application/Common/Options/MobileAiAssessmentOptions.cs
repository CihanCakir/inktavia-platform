namespace Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;

/// <summary>bff-marine-mobile/01 decisions 4 and 9 — config section <c>MarineIntelligence:Mobile</c>.</summary>
public sealed class MobileAiAssessmentOptions
{
    public const string SectionName = "MarineIntelligence:Mobile";

    public int StartsPerHour { get; set; } = 10;
    public int MaxActiveRuns { get; set; } = 2;
    public string ConsentTextVersion { get; set; } = "ai-training-v1";
}
