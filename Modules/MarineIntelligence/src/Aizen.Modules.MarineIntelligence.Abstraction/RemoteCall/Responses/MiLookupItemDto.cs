namespace Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;

/// <summary>Local copy of ReferenceData's R4 lookup item projection (cross-module boundary: MI never references
/// ReferenceData.Abstraction directly). <see cref="Code"/> is the language-neutral key.</summary>
public sealed class MiLookupItemDto
{
    public string Code { get; set; } = default!;
    public string GroupCode { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
}
