namespace Aizen.Core.AI.Abstraction.Knowledge;

public enum KnowledgeAccessKind
{
    /// <summary>Curated corpus every signed-in user may read (manuals, procedures, platform guides).</summary>
    Public = 1,

    /// <summary>Readable only by one user (for example a document the owner uploaded).</summary>
    Owner = 2,

    /// <summary>Readable by whoever the caller has verified as allowed for that vessel.</summary>
    Vessel = 3,
}

/// <summary>
/// Who may retrieve a document. It is stored on every chunk and enforced inside the index query, before any
/// ranking, so a chunk the caller may not read never reaches a prompt.
/// </summary>
public sealed record KnowledgeAccess
{
    private KnowledgeAccess(KnowledgeAccessKind kind, long? ownerUserId, long? vesselId)
    {
        Kind = kind;
        OwnerUserId = ownerUserId;
        VesselId = vesselId;
    }

    public KnowledgeAccessKind Kind { get; }
    public long? OwnerUserId { get; }
    public long? VesselId { get; }

    public static KnowledgeAccess Public { get; } = new(KnowledgeAccessKind.Public, null, null);

    public static KnowledgeAccess ForOwner(long ownerUserId)
    {
        if (ownerUserId <= 0) throw new ArgumentOutOfRangeException(nameof(ownerUserId));
        return new KnowledgeAccess(KnowledgeAccessKind.Owner, ownerUserId, null);
    }

    public static KnowledgeAccess ForVessel(long vesselId)
    {
        if (vesselId <= 0) throw new ArgumentOutOfRangeException(nameof(vesselId));
        return new KnowledgeAccess(KnowledgeAccessKind.Vessel, null, vesselId);
    }

    /// <summary>Rebuilds an access value read back from storage.</summary>
    public static KnowledgeAccess From(KnowledgeAccessKind kind, long? ownerUserId, long? vesselId) => kind switch
    {
        KnowledgeAccessKind.Public => Public,
        KnowledgeAccessKind.Owner => ForOwner(ownerUserId ?? 0),
        KnowledgeAccessKind.Vessel => ForVessel(vesselId ?? 0),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
