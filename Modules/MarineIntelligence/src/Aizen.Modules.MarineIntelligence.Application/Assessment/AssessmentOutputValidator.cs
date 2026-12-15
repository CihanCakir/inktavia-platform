namespace Aizen.Modules.MarineIntelligence.Application.Assessment;

public sealed record AssessmentOutputValidationResult(bool IsValid, string? ErrorCode, string? ErrorMessage)
{
    public static AssessmentOutputValidationResult Valid { get; } = new(true, null, null);
    public static AssessmentOutputValidationResult Invalid(string code, string message) => new(false, code, message);
}

public interface IAssessmentOutputValidator
{
    Task<AssessmentOutputValidationResult> ValidateAsync(AssessmentOutput? output, CancellationToken ct);
}

/// <summary>
/// Server-side validation of the model's structured output (decision 5) — runs regardless of whether the
/// provider also honored <c>ChatResponseFormat.ForJsonSchema</c>. The only async step is the ServiceCategoryCode
/// closed-list membership check (decision 6, dynamic source).
/// </summary>
public sealed class AssessmentOutputValidator : IAssessmentOutputValidator
{
    private readonly IServiceCategoryCatalog _categories;

    public AssessmentOutputValidator(IServiceCategoryCatalog categories)
    {
        _categories = categories;
    }

    public async Task<AssessmentOutputValidationResult> ValidateAsync(AssessmentOutput? output, CancellationToken ct)
    {
        if (output is null)
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Output is null.");
        if (!AssessmentLanguages.Supported.Contains(output.Language))
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Language must be tr, en or ar.");

        return output.Status switch
        {
            AssessmentOutputStatus.NeedsClarification => ValidateNeedsClarification(output),
            AssessmentOutputStatus.Assessment => await ValidateAssessmentAsync(output, ct),
            _ => AssessmentOutputValidationResult.Invalid("invalid-output", $"Unknown status '{output.Status}'."),
        };
    }

    private static AssessmentOutputValidationResult ValidateNeedsClarification(AssessmentOutput output)
    {
        if (output.Questions is null || output.Questions.Count is < 1 or > 3)
            return AssessmentOutputValidationResult.Invalid("invalid-output", "needs-clarification requires 1-3 questions.");
        if (output.Questions.Any(string.IsNullOrWhiteSpace))
            return AssessmentOutputValidationResult.Invalid("invalid-output", "A clarification question is empty.");

        return AssessmentOutputValidationResult.Valid;
    }

    private async Task<AssessmentOutputValidationResult> ValidateAssessmentAsync(AssessmentOutput output, CancellationToken ct)
    {
        if (output.Questions is { Count: > 0 })
            return AssessmentOutputValidationResult.Invalid("invalid-output", "assessment status must not carry clarification questions.");
        if (output.Summary is { Length: > 400 })
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Summary must be at most 400 characters.");
        if (string.IsNullOrWhiteSpace(output.ServiceCategoryCode))
            return AssessmentOutputValidationResult.Invalid("invalid-output", "ServiceCategoryCode is required.");

        var validCodes = await _categories.GetValidCodesAsync(ct);
        if (!validCodes.Contains(output.ServiceCategoryCode))
            return AssessmentOutputValidationResult.Invalid("invalid-output", $"ServiceCategoryCode '{output.ServiceCategoryCode}' is not in the allowed list.");

        if (string.IsNullOrWhiteSpace(output.Urgency) || !AssessmentPriorityCodes.ByName.ContainsKey(output.Urgency))
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Urgency must be Low, Normal, High, Urgent or Emergency.");

        if (output.Safety is null)
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Safety is required.");
        if (output.Safety.Level is not (AssessmentSafetyLevelCode.None or AssessmentSafetyLevelCode.Caution or AssessmentSafetyLevelCode.Danger))
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Safety.level must be none, caution or danger.");
        if (output.Safety.Advice is { Length: > 300 })
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Safety.advice must be at most 300 characters.");

        if (output.LikelyCauses is { Count: > 5 })
            return AssessmentOutputValidationResult.Invalid("invalid-output", "At most 5 likely causes.");
        if (output.LikelyCauses is not null)
        {
            foreach (var cause in output.LikelyCauses)
            {
                if (string.IsNullOrWhiteSpace(cause.Title) || string.IsNullOrWhiteSpace(cause.Likelihood))
                    return AssessmentOutputValidationResult.Invalid("invalid-output", "A likely cause is missing a title or likelihood.");
                if (cause.Evidence is null || cause.Evidence.Count == 0)
                    return AssessmentOutputValidationResult.Invalid("invalid-output", "A likely cause has no evidence.");
                foreach (var reference in cause.Evidence)
                {
                    if (!AssessmentEvidenceReferences.IsValid(reference))
                        return AssessmentOutputValidationResult.Invalid("invalid-output", $"Unknown evidence reference '{reference}'.");
                }
            }
        }

        if (output.Proposal is null)
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Proposal is required.");
        if (string.IsNullOrWhiteSpace(output.Proposal.Title) || output.Proposal.Title.Length > 120)
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Proposal.title must be 1-120 characters.");
        if (output.Proposal.Description is { Length: > 2000 })
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Proposal.description must be at most 2000 characters.");
        if (!validCodes.Contains(output.Proposal.ServiceCategoryCode))
            return AssessmentOutputValidationResult.Invalid("invalid-output", $"Proposal ServiceCategoryCode '{output.Proposal.ServiceCategoryCode}' is not in the allowed list.");
        if (!AssessmentPriorityCodes.ByName.ContainsKey(output.Proposal.Priority))
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Proposal.priority must be Low, Normal, High, Urgent or Emergency.");

        if (output.Confidence is < 0 or > 1)
            return AssessmentOutputValidationResult.Invalid("invalid-output", "Confidence must be between 0 and 1.");

        return AssessmentOutputValidationResult.Valid;
    }
}
