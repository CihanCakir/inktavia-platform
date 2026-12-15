namespace Aizen.Core.AI.Abstraction.Embeddings;

/// <summary>Some models (e5 family) embed questions and passages differently; adapters map this to prefixes.</summary>
public enum EmbeddingPurpose
{
    Document = 1,
    Query = 2,
}

/// <summary>
/// Provider-neutral embedding seam. The gateway adapter implements it over Microsoft.Extensions.AI
/// <c>IEmbeddingGenerator</c>; tests use a fake. <see cref="ModelId"/> is stored with every vector.
/// </summary>
public interface IAizenEmbeddingService
{
    string ModelId { get; }
    int Dimensions { get; }

    Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedAsync(
        IReadOnlyList<string> texts, EmbeddingPurpose purpose, CancellationToken cancellationToken);
}
