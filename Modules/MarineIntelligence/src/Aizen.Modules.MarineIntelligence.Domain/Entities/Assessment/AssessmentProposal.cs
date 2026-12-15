using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;

/// <summary>
/// The service-request proposal the owner controls (decision 1): the fields <c>CreateServiceRequestRequest</c>
/// takes, minus anything financial or location-coordinate. An EF owned type on <see cref="AssessmentEntity"/> —
/// stored inline, not a separate table. mi/05 turns an approved proposal into a real service request.
/// </summary>
public sealed class AssessmentProposal
{
    public const int TitleMaxLength = 120;
    public const int DescriptionMaxLength = 2000;

    private AssessmentProposal() { }

    public string Title { get; private set; } = default!;
    public string? Description { get; private set; }
    public string ServiceCategoryCode { get; private set; } = default!;
    public AssessmentPriority Priority { get; private set; }
    public string? LocationCityCode { get; private set; }
    public string? LocationMarinaName { get; private set; }

    public static AssessmentProposal Create(
        string title, string? description, string serviceCategoryCode, AssessmentPriority priority,
        string? locationCityCode, string? locationMarinaName)
    {
        Validate(title, description, serviceCategoryCode);
        return new AssessmentProposal
        {
            Title = title.Trim(),
            Description = description,
            ServiceCategoryCode = serviceCategoryCode,
            Priority = priority,
            LocationCityCode = locationCityCode,
            LocationMarinaName = locationMarinaName,
        };
    }

    /// <summary>Same validation as <see cref="Create"/> — the owner's edit goes through the identical rules.</summary>
    internal void Update(
        string title, string? description, string serviceCategoryCode, AssessmentPriority priority,
        string? locationCityCode, string? locationMarinaName)
    {
        Validate(title, description, serviceCategoryCode);
        Title = title.Trim();
        Description = description;
        ServiceCategoryCode = serviceCategoryCode;
        Priority = priority;
        LocationCityCode = locationCityCode;
        LocationMarinaName = locationMarinaName;
    }

    private static void Validate(string title, string? description, string serviceCategoryCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Length > TitleMaxLength)
            throw new ArgumentException($"Title must be at most {TitleMaxLength} characters.", nameof(title));
        if (description is { Length: > DescriptionMaxLength })
            throw new ArgumentException($"Description must be at most {DescriptionMaxLength} characters.", nameof(description));
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceCategoryCode);
    }
}
