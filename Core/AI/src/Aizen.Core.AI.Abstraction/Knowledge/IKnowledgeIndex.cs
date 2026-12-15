namespace Aizen.Core.AI.Abstraction.Knowledge;

/// <summary>A chunk ready to store: text, its embedding and everything needed to cite and filter it.</summary>
public sealed record IndexedChunk(
    Guid ChunkId,
    int Ordinal,
    string HeadingPath,
    string Text,
    string SearchText,
    ReadOnlyMemory<float> Embedding);

/// <summary>All chunks of one document version. Stored as a whole; replaces the previous version.</summary>
public sealed record IndexedDocument(
    string Collection,
    string SourceKey,
    Guid DocumentId,
    int Version,
    string ContentHash,
    string Title,
    string Language,
    KnowledgeAccess Access,
    string? SourceUri,
    string EmbeddingModel,
    IReadOnlyList<IndexedChunk> Chunks);

/// <summary>What the index already holds for a source key.</summary>
public sealed record IndexedDocumentState(Guid DocumentId, int Version, string ContentHash, string EmbeddingModel);

/// <summary>A chunk returned by one search leg, before fusion.</summary>
public sealed record IndexMatch(
    Guid ChunkId,
    Guid DocumentId,
    int DocumentVersion,
    string SourceKey,
    string Title,
    string HeadingPath,
    string Text,
    string? SourceUri,
    string Language,
    double Score);

/// <summary>
/// Storage for chunks and their embeddings. Implementations must apply <see cref="Retrieval.RetrievalScope"/>
/// inside the query and must only compare vectors produced by the same embedding model.
/// </summary>
public interface IKnowledgeIndex
{
    Task<IndexedDocumentState?> GetDocumentStateAsync(string collection, string sourceKey, CancellationToken cancellationToken);

    /// <summary>Atomically replaces every chunk stored for the document's source key.</summary>
    Task UpsertDocumentAsync(IndexedDocument document, CancellationToken cancellationToken);

    /// <returns>True when something was removed.</returns>
    Task<bool> DeleteDocumentAsync(string collection, string sourceKey, CancellationToken cancellationToken);

    /// <summary>Nearest chunks by cosine similarity; <see cref="IndexMatch.Score"/> is the similarity (higher is closer).</summary>
    Task<IReadOnlyList<IndexMatch>> VectorSearchAsync(
        string collection,
        ReadOnlyMemory<float> queryEmbedding,
        string embeddingModel,
        Retrieval.RetrievalScope scope,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>Keyword matches for an already normalized query; <see cref="IndexMatch.Score"/> is index specific.</summary>
    Task<IReadOnlyList<IndexMatch>> KeywordSearchAsync(
        string collection,
        string normalizedQuery,
        Retrieval.RetrievalScope scope,
        int limit,
        CancellationToken cancellationToken);
}
