using Aizen.Core.AI.Abstraction.Embeddings;
using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Retrieval;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Text;
using Microsoft.Extensions.Options;

namespace Aizen.Core.AI.Retrieval;

/// <summary>
/// Vector search and keyword search over the same scoped index, fused with Reciprocal Rank Fusion. Only hits that
/// pass the evidence rule are returned; when none do, <see cref="RetrievalResult.HasEvidence"/> is false and the
/// caller must say that no source was found.
/// </summary>
public sealed class HybridKnowledgeRetriever : IKnowledgeRetriever
{
    public const int MaxQueryChars = 2000;
    public const int MaxTopK = 50;

    private readonly IKnowledgeIndex _index;
    private readonly IAizenEmbeddingService _embeddings;
    private readonly RetrievalOptions _options;

    public HybridKnowledgeRetriever(IKnowledgeIndex index, IAizenEmbeddingService embeddings, IOptions<AizenAiOptions> options)
    {
        _index = index;
        _embeddings = embeddings;
        _options = options.Value.Retrieval;
    }

    public async Task<RetrievalResult> RetrieveAsync(RetrievalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Scope);
        Knowledge.KnowledgeKeys.ValidateCollection(request.Collection);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Query);
        if (request.Query.Length > MaxQueryChars)
            throw new ArgumentException($"Query is longer than {MaxQueryChars} characters.", nameof(request));

        var topK = request.TopK ?? _options.TopK;
        if (topK is < 1 or > MaxTopK) throw new ArgumentOutOfRangeException(nameof(request), "TopK must be between 1 and 50.");
        var candidates = topK * Math.Max(1, _options.CandidateMultiplier);

        var embedded = await _embeddings.EmbedAsync(new[] { request.Query }, EmbeddingPurpose.Query, cancellationToken);
        var vectorTask = _index.VectorSearchAsync(
            request.Collection, embedded[0], _embeddings.ModelId, request.Scope, candidates, cancellationToken);

        var normalized = SearchTextNormalizer.Normalize(request.Query);
        var keywordTask = normalized.Length == 0
            ? Task.FromResult<IReadOnlyList<IndexMatch>>(Array.Empty<IndexMatch>())
            : _index.KeywordSearchAsync(request.Collection, normalized, request.Scope, candidates, cancellationToken);

        var vector = await vectorTask;
        var keyword = await keywordTask;

        var fused = ReciprocalRankFusion.Fuse(
            new[] { vector.Select(m => m.ChunkId).ToList(), keyword.Select(m => m.ChunkId).ToList() }, _options.RrfK);

        var byId = vector.Concat(keyword).GroupBy(m => m.ChunkId).ToDictionary(g => g.Key, g => g.First());
        var vectorRank = vector.Select((m, i) => (m.ChunkId, Rank: i + 1, m.Score)).ToDictionary(x => x.ChunkId);
        var keywordRank = keyword.Select((m, i) => (m.ChunkId, Rank: i + 1)).ToDictionary(x => x.ChunkId, x => x.Rank);

        var perDocument = new Dictionary<Guid, int>();
        var hits = new List<RetrievalHit>();
        foreach (var (chunkId, score) in fused.OrderByDescending(x => x.Value).ThenBy(x => x.Key))
        {
            var hasVector = vectorRank.TryGetValue(chunkId, out var v);
            var hasKeyword = keywordRank.TryGetValue(chunkId, out var k);
            var isEvidence = (hasVector && v.Score >= _options.MinVectorScore) || (hasKeyword && _options.KeywordMatchIsEvidence);
            if (!isEvidence) continue;

            var match = byId[chunkId];
            var used = perDocument.GetValueOrDefault(match.DocumentId);
            if (_options.MaxChunksPerDocument > 0 && used >= _options.MaxChunksPerDocument) continue;
            perDocument[match.DocumentId] = used + 1;

            hits.Add(new RetrievalHit(
                $"S{hits.Count + 1}", match.ChunkId, match.DocumentId, match.DocumentVersion, match.SourceKey, match.Title,
                match.HeadingPath, match.Text, match.SourceUri, match.Language, score,
                hasVector ? v.Score : null, hasVector ? v.Rank : null, hasKeyword ? k : null));

            if (hits.Count == topK) break;
        }

        return new RetrievalResult(request.Query, hits, hits.Count > 0);
    }
}
