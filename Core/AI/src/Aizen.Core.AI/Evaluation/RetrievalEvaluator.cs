using System.Diagnostics;
using Aizen.Core.AI.Abstraction.Evaluation;
using Aizen.Core.AI.Abstraction.Retrieval;

namespace Aizen.Core.AI.Evaluation;

/// <summary>
/// Measures a retriever against a labelled question set: recall@K, MRR, how often "no source" is correctly
/// reported, and latency. The same set and code compare pgvector, Qdrant or embedding models (MI-A5-002).
/// </summary>
public sealed class RetrievalEvaluator
{
    public async Task<RetrievalEvalReport> EvaluateAsync(
        IKnowledgeRetriever retriever, IReadOnlyList<RetrievalEvalCase> cases, int k, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(retriever);
        ArgumentNullException.ThrowIfNull(cases);
        if (cases.Count == 0) throw new ArgumentException("At least one case is required.", nameof(cases));
        if (k < 1) throw new ArgumentOutOfRangeException(nameof(k));

        var results = new List<RetrievalEvalCaseResult>(cases.Count);
        foreach (var c in cases)
        {
            var watch = Stopwatch.StartNew();
            var result = await retriever.RetrieveAsync(new RetrievalRequest(c.Collection, c.Query, c.Scope, k), cancellationToken);
            watch.Stop();

            var expected = c.ExpectedSourceKeys.ToHashSet(StringComparer.Ordinal);
            int? rank = null;
            for (var i = 0; i < result.Hits.Count; i++)
            {
                if (!expected.Contains(result.Hits[i].SourceKey)) continue;
                rank = i + 1;
                break;
            }

            var answerable = expected.Count > 0;
            results.Add(new RetrievalEvalCaseResult(
                c.Id, rank is not null, rank, result.HasEvidence,
                answerable ? result.HasEvidence : !result.HasEvidence, watch.Elapsed));
        }

        var answerableResults = results.Where((_, i) => cases[i].ExpectedSourceKeys.Count > 0).ToList();
        var unanswerable = results.Where((_, i) => cases[i].ExpectedSourceKeys.Count == 0).ToList();
        var latencies = results.Select(r => r.Latency).OrderBy(t => t).ToList();

        return new RetrievalEvalReport(
            k,
            results.Count,
            answerableResults.Count == 0 ? 0 : answerableResults.Count(r => r.Hit) / (double)answerableResults.Count,
            answerableResults.Count == 0 ? 0 : answerableResults.Sum(r => r.FirstRelevantRank is { } rk ? 1.0 / rk : 0) / answerableResults.Count,
            unanswerable.Count == 0 ? null : unanswerable.Count(r => r.EvidenceCorrect) / (double)unanswerable.Count,
            Percentile(latencies, 0.50),
            Percentile(latencies, 0.95),
            results);
    }

    private static TimeSpan Percentile(IReadOnlyList<TimeSpan> sorted, double p)
        => sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1)];
}
