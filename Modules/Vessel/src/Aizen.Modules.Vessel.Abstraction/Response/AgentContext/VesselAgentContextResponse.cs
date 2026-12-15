namespace Aizen.Modules.Vessel.Abstraction.Response.AgentContext;

/// <summary>
/// Minimized vessel context for the MarineIntelligence agent's <c>get_vessel_context</c> tool
/// (marine-intelligence/03). Deliberately excludes anything that identifies the boat or the owner: no name, code,
/// slug, registration number, MMSI, IMO, call sign, serial numbers, coordinates, owner data, documents or media.
/// </summary>
public sealed record VesselAgentContextResponse(
    long VesselId,
    string VesselTypeCode,
    string? VesselUsageTypeCode,
    string? Brand,
    string? Model,
    int? ProductionYear,
    decimal? LengthValue,
    string? LengthUnitCode,
    string? HullMaterialCode,
    string? HomeCityCode,
    string? HomeMarinaName,
    IReadOnlyList<VesselAgentEngineDto> Engines);

/// <summary>One engine's minimized context. No serial number, no catalog ids.</summary>
public sealed record VesselAgentEngineDto(
    string EngineTypeCode,
    string FuelTypeCode,
    string? Brand,
    string? Model,
    int? HorsePower,
    int? ProductionYear,
    bool IsPrimary,
    string? PropulsionType);
