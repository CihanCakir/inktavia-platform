using System.Security.Cryptography;
using System.Text;
using Aizen.Core.AI.Abstraction.Embeddings;
using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Text;
using Microsoft.Extensions.Options;

namespace Aizen.Core.AI.Knowledge;

/// <summary>
/// Chunk → embed → store. A document is re-embedded only when its title, content or the embedding model changed;
/// each change creates a new version that replaces the previous one as a whole.
/// </summary>
public sealed class KnowledgeIngestionService : IKnowledgeIngestionService
{
    private readonly IKnowledgeIndex _index;
    private readonly IAizenEmbeddingService _embeddings;
    private readonly ITextChunker _chunker;
    private readonly AizenAiOptions _options;

    public KnowledgeIngestionService(
        IKnowledgeIndex index, IAizenEmbeddingService embeddings, ITextChunker chunker, IOptions<AizenAiOptions> options)
    {
        _index = index;
        _embeddings = embeddings;
        _chunker = chunker;
        _options = options.Value;
    }

    public async Task<IngestionResult> IngestAsync(KnowledgeDocumentInput document, CancellationToken cancellationToken)
    {
        Validate(document);

        var content = document.Content.Replace("\r\n", "\n").Trim();
        var hash = Hash(document.Title.Trim() + "\n" + content);
        var state = await _index.GetDocumentStateAsync(document.Collection, document.SourceKey, cancellationToken);

        if (state is not null && state.ContentHash == hash && state.EmbeddingModel == _embeddings.ModelId)
            return new IngestionResult(state.DocumentId, state.Version, 0, IngestionStatus.Unchanged);

        var chunks = _chunker.Split(content, _options.Chunking);
        if (chunks.Count == 0) throw new ArgumentException("The document has no text to index.", nameof(document));

        var vectors = new List<ReadOnlyMemory<float>>(chunks.Count);
        var batchSize = Math.Max(1, _options.Ingestion.EmbeddingBatchSize);
        foreach (var batch in chunks.Chunk(batchSize))
        {
            var inputs = batch.Select(c => EmbeddingText(document.Title, c)).ToArray();
            var embedded = await _embeddings.EmbedAsync(inputs, EmbeddingPurpose.Document, cancellationToken);
            if (embedded.Count != inputs.Length)
                throw new InvalidOperationException($"Embedding service returned {embedded.Count} vectors for {inputs.Length} inputs.");
            if (embedded.Any(v => v.Length != _embeddings.Dimensions))
                throw new InvalidOperationException($"Embedding service returned a vector that is not {_embeddings.Dimensions}-dimensional.");
            vectors.AddRange(embedded);
        }

        var indexed = chunks
            .Select((chunk, i) => new IndexedChunk(
                Guid.NewGuid(),
                chunk.Ordinal,
                chunk.HeadingPath,
                chunk.Text,
                SearchTextNormalizer.Normalize($"{document.Title} {chunk.HeadingPath} {chunk.Text}"),
                vectors[i]))
            .ToList();

        var documentId = state?.DocumentId ?? Guid.NewGuid();
        var version = (state?.Version ?? 0) + 1;

        await _index.UpsertDocumentAsync(new IndexedDocument(
            document.Collection, document.SourceKey, documentId, version, hash, document.Title.Trim(), document.Language,
            document.Access, document.SourceUri, _embeddings.ModelId, indexed), cancellationToken);

        return new IngestionResult(documentId, version, indexed.Count, state is null ? IngestionStatus.Created : IngestionStatus.Updated);
    }

    public Task<bool> RetractAsync(string collection, string sourceKey, CancellationToken cancellationToken)
    {
        KnowledgeKeys.ValidateCollection(collection);
        KnowledgeKeys.ValidateSourceKey(sourceKey);
        return _index.DeleteDocumentAsync(collection, sourceKey, cancellationToken);
    }

    /// <summary>Title and headings travel with every chunk so a chunk still means something on its own.</summary>
    internal static string EmbeddingText(string title, TextChunk chunk)
        => chunk.HeadingPath.Length == 0
            ? $"{title.Trim()}\n\n{chunk.Text}"
            : $"{title.Trim()}\n{chunk.HeadingPath}\n\n{chunk.Text}";

    private void Validate(KnowledgeDocumentInput document)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(document.Access);
        KnowledgeKeys.ValidateCollection(document.Collection);
        KnowledgeKeys.ValidateSourceKey(document.SourceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(document.Title);
        ArgumentException.ThrowIfNullOrWhiteSpace(document.Content);
        ArgumentException.ThrowIfNullOrWhiteSpace(document.Language);
        if (document.Content.Length > _options.Ingestion.MaxContentChars)
            throw new ArgumentException($"Content is longer than {_options.Ingestion.MaxContentChars} characters.", nameof(document));
    }


    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

}
