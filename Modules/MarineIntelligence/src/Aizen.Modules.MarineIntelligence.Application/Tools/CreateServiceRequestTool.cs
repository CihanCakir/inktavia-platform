using System.ComponentModel;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Requests;
using Aizen.Modules.MarineIntelligence.Application.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>
/// The only side-effecting tool (marine-intelligence/05, decision 4): creates and publishes exactly one real
/// service request, built from the stored, owner-approved proposal — never from model output. The model never
/// sees this tool's declaration (<c>ToolRegistry</c> excludes every level above <c>Prepare</c>) and never
/// triggers it directly; it runs only through <c>ToolGateway.InvokeApprovedAsync</c>, driven by a consumed
/// <c>ApprovalGrantEntity</c>.
/// </summary>
[Description("Creates and publishes one service request from an owner-approved proposal. Never callable by the model.")]
public sealed class CreateServiceRequestTool : IAgentTool
{
    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerOptions.Web);

    private readonly IMarineIntelligenceServiceRequestRemoteCall _remoteCall;
    private readonly IOptionsMonitor<ApprovalOptions> _options;

    public CreateServiceRequestTool(
        IMarineIntelligenceServiceRequestRemoteCall remoteCall, IOptionsMonitor<ApprovalOptions> options)
    {
        _remoteCall = remoteCall;
        _options = options;
    }

    public string Name => "create_service_request";
    public string Version => "1";
    public AgentActionLevel Level => AgentActionLevel.ExecuteLow;
    public Type ArgumentsType => typeof(CreateServiceRequestArgs);
    public TimeSpan Timeout => _options.CurrentValue.CreateServiceRequestTimeout;

    /// <summary>The content the owner actually approved — hashed to detect a tampered proposal (decision 4).
    /// Deliberately excludes <see cref="CreateServiceRequestArgs.IdempotencyKey"/> and
    /// <see cref="CreateServiceRequestArgs.SourceRunId"/>: those are plumbing, not something the owner approved,
    /// and the whole point of the hash is to catch a change in the approved content, not in the request's own
    /// identity.</summary>
    public static object BuildHashableContent(AssessmentProposal proposal, long ownerUserId, long vesselId) => new
    {
        OwnerUserId = ownerUserId,
        VesselId = vesselId,
        ServiceCategoryCode = proposal.ServiceCategoryCode,
        Title = proposal.Title,
        Description = proposal.Description,
        Priority = proposal.Priority.ToString(),
        LocationCityCode = proposal.LocationCityCode,
        LocationMarinaName = proposal.LocationMarinaName,
    };

    public static CreateServiceRequestArgs BuildArguments(
        AssessmentProposal proposal, long ownerUserId, long vesselId, Guid idempotencyKey, long sourceRunId) => new(
        ownerUserId, vesselId, proposal.ServiceCategoryCode, proposal.Title, proposal.Description,
        proposal.Priority.ToString(), proposal.LocationCityCode, proposal.LocationMarinaName,
        idempotencyKey, sourceRunId);

    public async Task<ToolOutcome> ExecuteAsync(ToolExecutionContext context, object arguments, CancellationToken ct)
    {
        var args = (CreateServiceRequestArgs)arguments;
        var request = new CreateMarineIntelligenceServiceRequestRemoteCallRequest(
            args.OwnerUserId, args.VesselId, args.ServiceCategoryCode, args.Title, args.Description, args.Priority,
            args.LocationCityCode, args.LocationMarinaName, args.IdempotencyKey, args.SourceRunId);

        var response = await _remoteCall.CreateAsync(request, _options.CurrentValue.CallerSecret, ct);

        var resultCode = response.StatusCode switch
        {
            HttpStatusCode.OK or HttpStatusCode.Created => ToolResultCodes.Ok,
            HttpStatusCode.UnprocessableEntity => ToolResultCodes.SrValidationFailed,
            HttpStatusCode.NotFound => ToolResultCodes.SrVesselNotOwned,
            HttpStatusCode.Unauthorized => ToolResultCodes.SrCallerUnauthorized,
            _ => ToolResultCodes.SrUnavailable,
        };

        if (resultCode != ToolResultCodes.Ok)
            return new ToolOutcome(ToolOutcomeStatus.Error, resultCode, null);

        if (response.Content is null)
            return new ToolOutcome(ToolOutcomeStatus.Error, ToolResultCodes.SrUnavailable, null);

        var payload = JsonSerializer.SerializeToElement(response.Content, PayloadOptions);
        return new ToolOutcome(ToolOutcomeStatus.Success, ToolResultCodes.Ok, payload);
    }
}

/// <summary>The typed arguments this tool deserializes into — never built from model output (decision 4); the
/// gateway always constructs this itself from the stored proposal.</summary>
public sealed record CreateServiceRequestArgs(
    [property: JsonRequired] long OwnerUserId,
    [property: JsonRequired] long VesselId,
    [property: JsonRequired] string ServiceCategoryCode,
    [property: JsonRequired] string Title,
    string? Description,
    [property: JsonRequired] string Priority,
    string? LocationCityCode,
    string? LocationMarinaName,
    [property: JsonRequired] Guid IdempotencyKey,
    [property: JsonRequired] long SourceRunId);
