namespace Aizen.Core.AI.Retrieval;

/// <summary>
/// Reciprocal Rank Fusion: score = Σ 1 / (k + rank) over every ranking a candidate appears in. Uses ranks only,
/// so vector similarities and BM25 scores, which are on different scales, can be combined without tuning weights.
/// </summary>
public static class ReciprocalRankFusion
{
    public static IReadOnlyDictionary<TKey, double> Fuse<TKey>(IEnumerable<IReadOnlyList<TKey>> rankings, int k)
        where TKey : notnull
    {
        if (k < 1) throw new ArgumentOutOfRangeException(nameof(k));

        var scores = new Dictionary<TKey, double>();
        foreach (var ranking in rankings)
        {
            for (var i = 0; i < ranking.Count; i++)
                scores[ranking[i]] = scores.GetValueOrDefault(ranking[i]) + 1.0 / (k + i + 1);
        }

        return scores;
    }
}
