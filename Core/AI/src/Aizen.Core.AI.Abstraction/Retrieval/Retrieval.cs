using Aizen.Core.AI.Abstraction.Knowledge;

namespace Aizen.Core.AI.Abstraction.Retrieval;

/// <summary>
/// What the caller may read. Build it from verified identity and ownership checks, never from request input:
/// <see cref="VesselIds"/> must come from the Vessel module's ownership answer for <see cref="UserId"/>.
/// </summary>
public sealed record RetrievalScope
{
    public RetrievalScope(long? userId, IReadOnlyCollection<long>? vesselIds = null, bool includePublic = true)
    {
        if (userId is <= 0) throw new ArgumentOutOfRangeException(nameof(userId));
        if (vesselIds?.Any(id => id <= 0) == true) throw new ArgumentOutOfRangeException(nameof(vesselIds));

        UserId = userId;
        VesselIds = vesselIds?.Distinct().ToArray() ?? Array.Empty<long>();
        IncludePublic = includePublic;
    }

    public long? UserId { get; }
    public IReadOnlyCollection<long> VesselIds { get; }
    public bool IncludePublic { get; }

    /// <summary>Only the curated public corpus.</summary>
    public static RetrievalScope PublicOnly { get; } = new(userId: null);

    public bool Allows(KnowledgeAccess access) => access.Kind switch
    {
        KnowledgeAccessKind.Public => IncludePublic,
        KnowledgeAccessKind.Owner => UserId is not null && access.OwnerUserId == UserId,
        KnowledgeAccessKind.Vessel => access.VesselId is not null && VesselIds.Contains(access.VesselId.Value),
        _ => false,
    };
}

public sealed record RetrievalRequest(string Collection, string Query, RetrievalScope Scope, int? TopK = null);

/// <summary>A fused result. <see cref="Marker"/> ("S1", "S2", ...) is how an answer cites it.</summary>
public sealed record RetrievalHit(
    string Marker,
    Guid ChunkId,
    Guid DocumentId,
    int DocumentVersion,
    string SourceKey,
    string Title,
    string HeadingPath,
    string Text,
    string? SourceUri,
    string Language,
    double FusedScore,
    double? VectorScore,
    int? VectorRank,
    int? KeywordRank);

/// <param name="HasEvidence">
/// False when nothing passed the evidence threshold. The caller must then answer "no source found" instead of
/// letting the model answer from memory.
/// </param>
public sealed record RetrievalResult(string Query, IReadOnlyList<RetrievalHit> Hits, bool HasEvidence);

public interface IKnowledgeRetriever
{
    Task<RetrievalResult> RetrieveAsync(RetrievalRequest request, CancellationToken cancellationToken);
}

/// <summary>Prompt-ready context: numbered sources plus the hits they map to.</summary>
public sealed record GroundedContext(string Text, IReadOnlyList<RetrievalHit> Sources);

/// <param name="CitedMarkers">Markers the answer used that exist in the context.</param>
/// <param name="UnknownMarkers">Markers the answer used that were never provided (a fabricated citation).</param>
public sealed record CitationCheck(IReadOnlyList<string> CitedMarkers, IReadOnlyList<string> UnknownMarkers)
{
    public bool HasCitation => CitedMarkers.Count > 0;
    public bool IsValid => HasCitation && UnknownMarkers.Count == 0;
}
