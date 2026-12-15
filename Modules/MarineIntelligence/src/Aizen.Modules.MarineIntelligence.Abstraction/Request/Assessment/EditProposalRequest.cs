namespace Aizen.Modules.MarineIntelligence.Abstraction.Request.Assessment;

public sealed record EditProposalRequest(
    string Title, string? Description, string ServiceCategoryCode, string Priority,
    string? LocationCityCode, string? LocationMarinaName);
