namespace Aizen.Core.AI.Abstraction.Knowledge;

public enum IngestionStatus
{
    Created = 1,
    Updated = 2,

    /// <summary>Same content and same embedding model as the stored version; nothing was embedded.</summary>
    Unchanged = 3,
}

public sealed record IngestionResult(Guid DocumentId, int Version, int ChunkCount, IngestionStatus Status);

public interface IKnowledgeIngestionService
{
    /// <summary>Chunks, embeds and stores a document, creating a new version only when its content changed.</summary>
    Task<IngestionResult> IngestAsync(KnowledgeDocumentInput document, CancellationToken cancellationToken);

    /// <summary>Removes a document so it can no longer be retrieved or cited.</summary>
    Task<bool> RetractAsync(string collection, string sourceKey, CancellationToken cancellationToken);
}
