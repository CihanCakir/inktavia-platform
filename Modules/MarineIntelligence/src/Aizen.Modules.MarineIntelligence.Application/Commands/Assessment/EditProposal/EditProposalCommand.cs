using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.EditProposal;

/// <summary>Only for a succeeded run whose proposal is not yet submitted (mi/05 adds "submitted" — this spec
/// has no such state, so any succeeded run's proposal may be edited).</summary>
public sealed class EditProposalCommand : AizenCommand<EditProposalResponse>
{
    public long OwnerUserId { get; }
    public long RunId { get; }
    public string Title { get; }
    public string? Description { get; }
    public string ServiceCategoryCode { get; }
    public string Priority { get; }
    public string? LocationCityCode { get; }
    public string? LocationMarinaName { get; }

    public EditProposalCommand(
        long ownerUserId, long runId, string title, string? description, string serviceCategoryCode,
        string priority, string? locationCityCode, string? locationMarinaName)
    {
        OwnerUserId = ownerUserId;
        RunId = runId;
        Title = title;
        Description = description;
        ServiceCategoryCode = serviceCategoryCode;
        Priority = priority;
        LocationCityCode = locationCityCode;
        LocationMarinaName = locationMarinaName;
    }
}

public sealed record EditProposalResponse(long RunId);
