using System.ComponentModel;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Requests;

namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>The first tool (marine-intelligence/03): a minimized, ownership-checked read of the run's own vessel.</summary>
[Description("Reads the owner's vessel profile for the run's own vessel — type, usage, specification, home " +
    "port and engines. Never includes anything that identifies the boat or the owner.")]
public sealed class GetVesselContextTool : IAgentTool
{
    // camelCase to match the schema AIJsonUtilities publishes for this tool's arguments — the model sees one
    // consistent casing convention for everything this tool touches.
    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerOptions.Web);

    private readonly IMarineIntelligenceVesselRemoteCall _remoteCall;

    public GetVesselContextTool(IMarineIntelligenceVesselRemoteCall remoteCall)
    {
        _remoteCall = remoteCall;
    }

    public string Name => "get_vessel_context";
    public string Version => "1";
    public AgentActionLevel Level => AgentActionLevel.Read;
    public Type ArgumentsType => typeof(GetVesselContextArgs);
    public TimeSpan Timeout => TimeSpan.FromSeconds(10);

    public async Task<ToolOutcome> ExecuteAsync(ToolExecutionContext context, object arguments, CancellationToken ct)
    {
        // The run's own owner and vessel — never a user id or vessel id read from the model's arguments. The
        // gateway's scope check (step 5) already guarantees arguments.VesselId equals context.VesselId by the
        // time ExecuteAsync runs; using context here instead of arguments is defense in depth, not a workaround.
        var response = await _remoteCall.GetVesselAgentContextAsync(
            new VesselAgentContextRemoteCallRequest(context.VesselId, context.OwnerUserId), ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return new ToolOutcome(ToolOutcomeStatus.Success, ToolResultCodes.NotFound, null);

        if (!response.IsSuccessStatusCode || response.Content is null)
            throw new InvalidOperationException(
                $"Vessel agent-context remote call returned an unexpected status {(int)response.StatusCode}.");

        var payload = JsonSerializer.SerializeToElement(response.Content, PayloadOptions);
        return new ToolOutcome(ToolOutcomeStatus.Success, ToolResultCodes.Ok, payload);
    }
}

public sealed record GetVesselContextArgs([property: JsonRequired] long VesselId);
