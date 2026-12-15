using Aizen.Core.AI.Abstraction.Retrieval;

namespace Aizen.Core.AI.Abstraction.Evaluation;

/// <summary>A labelled question. <see cref="ExpectedSourceKeys"/> empty means "no source should be found".</summary>
public sealed record RetrievalEvalCase(
    string Id,
    string Collection,
    string Query,
    IReadOnlyCollection<string> ExpectedSourceKeys,
    RetrievalScope Scope,
    string? Language = null);

public sealed record RetrievalEvalCaseResult(
    string Id,
    bool Hit,
    int? FirstRelevantRank,
    bool HasEvidence,
    bool EvidenceCorrect,
    TimeSpan Latency);

/// <param name="RecallAtK">Share of answerable cases with at least one expected source in the top K.</param>
/// <param name="MeanReciprocalRank">Mean of 1/rank of the first expected source over answerable cases.</param>
/// <param name="NoAnswerAccuracy">Share of unanswerable cases where the retriever correctly reported no evidence.</param>
public sealed record RetrievalEvalReport(
    int K,
    int CaseCount,
    double RecallAtK,
    double MeanReciprocalRank,
    double? NoAnswerAccuracy,
    TimeSpan P50Latency,
    TimeSpan P95Latency,
    IReadOnlyList<RetrievalEvalCaseResult> Cases);
