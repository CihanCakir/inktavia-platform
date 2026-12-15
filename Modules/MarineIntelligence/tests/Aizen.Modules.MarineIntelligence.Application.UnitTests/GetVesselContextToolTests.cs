using System.Net;
using System.Text.Json;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Requests;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using FluentAssertions;
using NSubstitute;
using Refit;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

public sealed class GetVesselContextToolTests
{
    private const long RunId = 1;
    private const long OwnerUserId = 42;
    private const long VesselId = 100;

    private static ToolExecutionContext Context() => new(RunId, OwnerUserId, VesselId, "corr-1");

    [Fact]
    public async Task ExecuteAsync_CallsRemoteCall_WithRunOwnerId_NeverAnArgumentsValue()
    {
        var remoteCall = Substitute.For<IMarineIntelligenceVesselRemoteCall>();
        remoteCall.GetVesselAgentContextAsync(Arg.Any<VesselAgentContextRemoteCallRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ApiResponse<VesselAgentContextRemoteCallResponse>(
                new HttpResponseMessage(HttpStatusCode.NotFound), null!, new RefitSettings()));
        var tool = new GetVesselContextTool(remoteCall);

        // GetVesselContextArgs only ever carries VesselId — there is no UserId field to smuggle an owner id
        // through at all (strict deserialization would reject an extra one); this proves ExecuteAsync still
        // reaches for context.OwnerUserId rather than anything on arguments.
        await tool.ExecuteAsync(Context(), new GetVesselContextArgs(VesselId), CancellationToken.None);

        await remoteCall.Received(1).GetVesselAgentContextAsync(
            Arg.Is<VesselAgentContextRemoteCallRequest>(r => r.UserId == OwnerUserId && r.VesselId == VesselId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_VesselNotFound_ReturnsSuccess_NotFound_NullPayload()
    {
        var remoteCall = Substitute.For<IMarineIntelligenceVesselRemoteCall>();
        remoteCall.GetVesselAgentContextAsync(Arg.Any<VesselAgentContextRemoteCallRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ApiResponse<VesselAgentContextRemoteCallResponse>(
                new HttpResponseMessage(HttpStatusCode.NotFound), null!, new RefitSettings()));
        var tool = new GetVesselContextTool(remoteCall);

        var outcome = await tool.ExecuteAsync(Context(), new GetVesselContextArgs(VesselId), CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Success);
        outcome.ResultCode.Should().Be(ToolResultCodes.NotFound);
        outcome.Payload.Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_VesselFound_ReturnsSuccess_Ok_WithPayload()
    {
        var response = new VesselAgentContextRemoteCallResponse(
            VesselId, "SAILBOAT", "PRIVATE", "Beneteau", "Oceanis", 2018,
            12.5m, "M", "FIBERGLASS", "IST", "Marina A", Array.Empty<VesselAgentEngineRemoteCallDto>());
        var remoteCall = Substitute.For<IMarineIntelligenceVesselRemoteCall>();
        remoteCall.GetVesselAgentContextAsync(Arg.Any<VesselAgentContextRemoteCallRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ApiResponse<VesselAgentContextRemoteCallResponse>(
                new HttpResponseMessage(HttpStatusCode.OK), response, new RefitSettings()));
        var tool = new GetVesselContextTool(remoteCall);

        var outcome = await tool.ExecuteAsync(Context(), new GetVesselContextArgs(VesselId), CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Success);
        outcome.ResultCode.Should().Be(ToolResultCodes.Ok);
        outcome.Payload.Should().NotBeNull();
        outcome.Payload!.Value.GetProperty("vesselId").GetInt64().Should().Be(VesselId);
        outcome.Payload.Value.GetProperty("brand").GetString().Should().Be("Beneteau");
    }
}
