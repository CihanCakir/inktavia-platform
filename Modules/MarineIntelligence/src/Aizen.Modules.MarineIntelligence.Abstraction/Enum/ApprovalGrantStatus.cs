namespace Aizen.Modules.MarineIntelligence.Abstraction.Enum;

/// <summary>Lifecycle of one <c>ApprovalGrantEntity</c> (marine-intelligence/05, decision 3). At most one
/// <see cref="Active"/> grant per run (unique filtered index).</summary>
public enum ApprovalGrantStatus
{
    Active = 1,
    Consumed = 2,
    Expired = 3,
    Revoked = 4
}
