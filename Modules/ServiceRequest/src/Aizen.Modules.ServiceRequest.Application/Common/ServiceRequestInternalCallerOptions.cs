namespace Aizen.Modules.ServiceRequest.Application.Common;

/// <summary>Bound from <c>ServiceRequest:Internal</c> (marine-intelligence/05 decision 6). Empty by default —
/// the internal create endpoint then fails closed with 401 for every caller, never open.</summary>
public sealed class ServiceRequestInternalCallerOptions
{
    public const string SectionName = "ServiceRequest:Internal";

    /// <summary>Shared secret the MarineIntelligence module must present in the
    /// <c>X-Aizen-Internal-Secret</c> header (<c>Aizen.Core.InfoAccessor.Abstraction.AizenAuthHeaders.InternalCallerSecret</c>).</summary>
    public string MiCallerSecret { get; set; } = string.Empty;
}
