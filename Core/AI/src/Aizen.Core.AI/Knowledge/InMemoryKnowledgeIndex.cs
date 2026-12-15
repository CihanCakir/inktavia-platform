using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Retrieval;
using Aizen.Core.AI.Text;

namespace Aizen.Core.AI.Knowledge;

/// <summary>
/// Process-local index for tests, local development and evaluation runs. Cosine similarity over every allowed
/// chunk plus BM25 keyword scoring. Not for production: nothing survives a restart and nothing is shared
/// between replicas.
/// </summary>
public sealed class InMemoryKnowledgeIndex : IKnowledgeIndex
{
    private const double K1 = 1.2;
    private const double B = 0.75;

    private readonly object _gate = new();
    private readonly Dictionary<(string Collection, string SourceKey), IndexedDocument> _documents = new();

    public Task<IndexedDocumentState?> GetDocumentStateAsync(
        string collection, string sourceKey, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_documents.TryGetValue((collection, sourceKey), out var document)
                ? new IndexedDocumentState(document.DocumentId, document.Version, document.ContentHash, document.EmbeddingModel)
                : null);
        }
    }

    public Task UpsertDocumentAsync(IndexedDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        lock (_gate) _documents[(document.Collection, document.SourceKey)] = document;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteDocumentAsync(string collection, string sourceKey, CancellationToken cancellationToken)
    {
        lock (_gate) return Task.FromResult(_documents.Remove((collection, sourceKey)));
    }

    public Task<IReadOnlyList<IndexMatch>> VectorSearchAsync(
        string collection,
        ReadOnlyMemory<float> queryEmbedding,
        string embeddingModel,
        RetrievalScope scope,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = queryEmbedding.Span.ToArray();
        IReadOnlyList<IndexMatch> matches = Allowed(collection, scope)
            .Where(x => string.Equals(x.Document.EmbeddingModel, embeddingModel, StringComparison.Ordinal))
            .Where(x => x.Chunk.Embedding.Length == query.Length)
            .Select(x => ToMatch(x.Document, x.Chunk, Cosine(query, x.Chunk.Embedding.Span)))
            .OrderByDescending(m => m.Score)
            .Take(limit)
            .ToList();
        return Task.FromResult(matches);
    }

    public Task<IReadOnlyList<IndexMatch>> KeywordSearchAsync(
        string collection, string normalizedQuery, RetrievalScope scope, int limit, CancellationToken cancellationToken)
    {
        var terms = SearchTextNormalizer.Tokenize(normalizedQuery).Distinct().ToArray();
        if (terms.Length == 0) return Task.FromResult<IReadOnlyList<IndexMatch>>(Array.Empty<IndexMatch>());

        List<(IndexedDocument Document, IndexedChunk Chunk, string[] Tokens)> corpus;
        lock (_gate)
        {
            corpus = _documents.Values
                .Where(d => d.Collection == collection)
                .SelectMany(d => d.Chunks.Select(c => (d, c, SearchTextNormalizer.Tokenize(c.SearchText).ToArray())))
                .ToList();
        }

        if (corpus.Count == 0) return Task.FromResult<IReadOnlyList<IndexMatch>>(Array.Empty<IndexMatch>());

        // Statistics come from the whole collection so a caller's scope does not change scores.
        var averageLength = corpus.Average(x => x.Tokens.Length);
        var documentFrequency = terms.ToDictionary(t => t, t => corpus.Count(x => x.Tokens.Contains(t)));

        IReadOnlyList<IndexMatch> matches = corpus
            .Where(x => scope.Allows(x.Document.Access))
            .Select(x => (x.Document, x.Chunk, Score: Bm25(x.Tokens, terms, documentFrequency, corpus.Count, averageLength)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(limit)
            .Select(x => ToMatch(x.Document, x.Chunk, x.Score))
            .ToList();
        return Task.FromResult(matches);
    }

    private List<(IndexedDocument Document, IndexedChunk Chunk)> Allowed(string collection, RetrievalScope scope)
    {
        lock (_gate)
        {
            return _documents.Values
                .Where(d => d.Collection == collection && scope.Allows(d.Access))
                .SelectMany(d => d.Chunks.Select(c => (d, c)))
                .ToList();
        }
    }

    private static double Bm25(
        string[] tokens, string[] terms, IReadOnlyDictionary<string, int> documentFrequency, int corpusSize, double averageLength)
    {
        var score = 0.0;
        foreach (var term in terms)
        {
            var frequency = tokens.Count(t => t == term);
            if (frequency == 0) continue;

            var df = documentFrequency[term];
            var idf = Math.Log(1 + (corpusSize - df + 0.5) / (df + 0.5));
            score += idf * frequency * (K1 + 1) / (frequency + K1 * (1 - B + B * tokens.Length / averageLength));
        }

        return score;
    }

    private static double Cosine(float[] a, ReadOnlySpan<float> b)
    {
        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        return normA == 0 || normB == 0 ? 0 : dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }

    private static IndexMatch ToMatch(IndexedDocument document, IndexedChunk chunk, double score) => new(
        chunk.ChunkId, document.DocumentId, document.Version, document.SourceKey, document.Title, chunk.HeadingPath,
        chunk.Text, document.SourceUri, document.Language, score);
}
