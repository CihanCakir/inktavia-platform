using Aizen.Core.Domain;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;

/// <summary>
/// The owner's input for one run (marine-intelligence/04): the redacted problem text and, once asked, the
/// clarification round. Kept off <see cref="AgentRunEntity"/> itself — that entity is a generic, reusable run
/// state machine — scoped to the run by <see cref="AgentRunId"/> (standalone row, no navigation property).
/// Text here is ALWAYS the redacted text; raw owner text is never persisted (decision 8).
/// </summary>
[DocumentationInfo("Agent run input entity", "The owner's redacted problem text and clarification round for one run.")]
[NoMessagebusSync]
public sealed class AgentRunInputEntity : AizenEntityWithAudit
{
    public const int LanguageMaxLength = 8;

    private AgentRunInputEntity() { }

    public long AgentRunId { get; private set; }
    public string Language { get; private set; } = default!;
    public string ProblemTextRedacted { get; private set; } = default!;

    /// <summary>JSON array of the model's clarification questions (1-3), null until asked.</summary>
    public string? ClarificationQuestionsJson { get; private set; }

    /// <summary>JSON array of the owner's redacted answers, null until answered.</summary>
    public string? ClarificationAnswersRedactedJson { get; private set; }

    public static AgentRunInputEntity Create(long agentRunId, string language, string problemTextRedacted)
    {
        if (agentRunId <= 0) throw new ArgumentOutOfRangeException(nameof(agentRunId));
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentException.ThrowIfNullOrWhiteSpace(problemTextRedacted);

        return new AgentRunInputEntity
        {
            AgentRunId = agentRunId,
            Language = language,
            ProblemTextRedacted = problemTextRedacted,
            IsActive = true,
        };
    }

    /// <summary>Records the model's clarification questions for this round. Overwrites any previous round —
    /// decision 4 allows at most one clarification round per run, enforced by the executor, not here.</summary>
    public void SetClarificationQuestions(string questionsJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questionsJson);
        ClarificationQuestionsJson = questionsJson;
    }

    public void SetClarificationAnswers(string answersRedactedJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(answersRedactedJson);
        ClarificationAnswersRedactedJson = answersRedactedJson;
    }

    /// <summary>Decision 10: when the owner's request did not name a language, the run is created with the
    /// placeholder "auto" and the executor corrects it to the model's own detected/reported language as soon as
    /// the first valid output comes back — before anything else (safety keyword check, persistence) reads it.</summary>
    public void SetLanguage(string language)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        Language = language;
    }
}
