namespace Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;

/// <summary>
/// Local copy of Vessel's <c>VesselAgentContextResponse</c> (cross-module boundary: MarineIntelligence never
/// references Vessel.Abstraction directly). Keep in lockstep with the Vessel-side DTO by hand.
/// </summary>
public sealed record VesselAgentContextRemoteCallResponse(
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
    IReadOnlyList<VesselAgentEngineRemoteCallDto> Engines);

public sealed record VesselAgentEngineRemoteCallDto(
    string EngineTypeCode,
    string FuelTypeCode,
    string? Brand,
    string? Model,
    int? HorsePower,
    int? ProductionYear,
    bool IsPrimary,
    string? PropulsionType);
