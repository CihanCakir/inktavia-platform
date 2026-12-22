using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Usage;

namespace Aizen.Core.AI.Abstraction.Settings;

/// <summary>Bound from the <c>AizenAI</c> configuration section.</summary>
public sealed class AizenAiOptions
{
    public const string SectionName = "AizenAI";

    public ChunkingOptions Chunking { get; set; } = new();
    public RetrievalOptions Retrieval { get; set; } = new();
    public IngestionOptions Ingestion { get; set; } = new();
    public BudgetOptions Budget { get; set; } = new();
    public RedactionOptions Redaction { get; set; } = new();
    public List<ModelPrice> Pricing { get; set; } = new();
}

public sealed class RetrievalOptions
{
    public int TopK { get; set; } = 5;

    /// <summary>Each search leg fetches TopK × this many candidates before fusion.</summary>
    public int CandidateMultiplier { get; set; } = 4;

    /// <summary>Reciprocal Rank Fusion constant; 60 is the value from the original paper.</summary>
    public int RrfK { get; set; } = 60;

    /// <summary>
    /// Cosine similarity a vector hit needs to count as evidence. Model specific: calibrate it with the evaluation
    /// set before relying on it.
    /// </summary>
    public double MinVectorScore { get; set; } = 0.5;

    /// <summary>Whether a keyword match alone counts as evidence.</summary>
    public bool KeywordMatchIsEvidence { get; set; } = true;

    /// <summary>Limits how many chunks one document may contribute, so one long manual cannot fill every slot.</summary>
    public int MaxChunksPerDocument { get; set; } = 2;
}

public sealed class IngestionOptions
{
    public int EmbeddingBatchSize { get; set; } = 32;

    /// <summary>Rejects larger inputs; extraction or splitting must happen before ingestion.</summary>
    public int MaxContentChars { get; set; } = 2_000_000;
}

/// <summary>Limits in USD. Null disables a limit.</summary>
public sealed class BudgetOptions
{
    public decimal? DailyLimitUsd { get; set; }
    public decimal? PerUserDailyLimitUsd { get; set; }
    public decimal? PerRunLimitUsd { get; set; }

    /// <summary>Calendar month (UTC) limit across all callers (MI-COST-01). Null disables it.</summary>
    public decimal? MonthlyLimitUsd { get; set; }

    /// <summary>
    /// Share of a limit (0–1) at which a warning is logged once per limit and period, before calls are stopped.
    /// Null disables warnings.
    /// </summary>
    public decimal? WarnAtRatio { get; set; } = 0.8m;
}

public sealed class RedactionOptions
{
    public bool Enabled { get; set; } = true;
}
