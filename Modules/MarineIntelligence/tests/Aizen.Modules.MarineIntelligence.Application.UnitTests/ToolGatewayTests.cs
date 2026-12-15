using System.Text.Json.Serialization;
using Aizen.Core.UnitOfWork.Abstraction;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>
/// Covers the 8-step order in <c>ToolGateway.InvokeAsync</c> (marine-intelligence/03): run availability, the
/// tool allow-list, the action-level policy, strict argument deserialization, the vessel scope check, recording
/// the attempt, execution under a timeout, and closing the step.
/// </summary>
public sealed class ToolGatewayTests
{
    private const long RunId = 1;
    private const string ExecutorId = "exec-1";
    private const long OwnerUserId = 42;
    private const long VesselId = 100;

    private static AgentRunEntity RunningRun(string executorId = ExecutorId, DateTime? leaseStartUtc = null)
    {
        var run = AgentRunEntity.Create(OwnerUserId, VesselId);
        run.Start(executorId, leaseStartUtc ?? DateTime.UtcNow, TimeSpan.FromMinutes(10));
        return run;
    }

    private static ToolGateway BuildGateway(
        FakeAgentRunRepository runRepo, IEnumerable<IAgentTool> tools, IEnumerable<string>? enabledNames = null,
        IAizenUnitOfWork<MarineIntelligenceDbContext>? uow = null)
    {
        var data = new Dictionary<string, string?>();
        if (enabledNames is not null)
        {
            var i = 0;
            foreach (var name in enabledNames) data[$"MarineIntelligence:Tools:Enabled:{i++}"] = name;
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(data).Build();
        var registry = new ToolRegistry(tools, configuration);
        var db = new MarineIntelligenceDbContext(new DbContextOptionsBuilder<MarineIntelligenceDbContext>()
            .UseInMemoryDatabase($"mi-toolgateway-{Guid.NewGuid():N}").Options);
        return new ToolGateway(
            runRepo, registry, db, uow ?? Substitute.For<IAizenUnitOfWork<MarineIntelligenceDbContext>>(), TimeProvider.System);
    }

    private static FakeAgentRunRepository RepositoryWith(AgentRunEntity run)
    {
        var repo = new FakeAgentRunRepository();
        repo.Add(RunId, run);
        return repo;
    }

    [Fact]
    public async Task InvokeAsync_UnknownTool_Rejected_ToolNotAllowed_AndPersistsFailedStep()
    {
        var run = RunningRun();
        var gateway = BuildGateway(RepositoryWith(run), Array.Empty<IAgentTool>());

        var outcome = await gateway.InvokeAsync(RunId, ExecutorId, "nonexistent_tool", "{}", CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Rejected);
        outcome.ResultCode.Should().Be(ToolResultCodes.ToolNotAllowed);
        run.Steps.Should().ContainSingle();
        run.Steps.Single().ToolInvocation!.ResultCode.Should().Be(ToolResultCodes.ToolNotAllowed);
    }

    [Fact]
    public async Task InvokeAsync_DisabledTool_Rejected_ToolNotAllowed()
    {
        var run = RunningRun();
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "other_tool" });

        var outcome = await gateway.InvokeAsync(RunId, ExecutorId, "some_tool", "{}", CancellationToken.None);

        outcome.ResultCode.Should().Be(ToolResultCodes.ToolNotAllowed);
        tool.ExecuteCallCount.Should().Be(0);
    }

    [Fact]
    public async Task InvokeAsync_ExtraArgumentField_Rejected_InvalidArguments()
    {
        var run = RunningRun();
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, ExecutorId, "some_tool", $"{{\"VesselId\":{VesselId},\"extra\":1}}", CancellationToken.None);

        outcome.ResultCode.Should().Be(ToolResultCodes.InvalidArguments);
        run.Steps.Single().ToolInvocation!.ResultCode.Should().Be(ToolResultCodes.InvalidArguments);
        tool.ExecuteCallCount.Should().Be(0);
    }

    [Fact]
    public async Task InvokeAsync_WrongArgumentType_Rejected_InvalidArguments()
    {
        var run = RunningRun();
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, ExecutorId, "some_tool", "{\"VesselId\":\"not-a-number\"}", CancellationToken.None);

        outcome.ResultCode.Should().Be(ToolResultCodes.InvalidArguments);
    }

    [Fact]
    public async Task InvokeAsync_MissingRequiredArgument_Rejected_InvalidArguments()
    {
        var run = RunningRun();
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(RunId, ExecutorId, "some_tool", "{}", CancellationToken.None);

        outcome.ResultCode.Should().Be(ToolResultCodes.InvalidArguments);
    }

    [Fact]
    public async Task InvokeAsync_VesselIdArgumentNamesAnotherVessel_Rejected_ScopeMismatch()
    {
        var run = RunningRun();
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, ExecutorId, "some_tool", $"{{\"VesselId\":{VesselId + 1}}}", CancellationToken.None);

        outcome.ResultCode.Should().Be(ToolResultCodes.ScopeMismatch);
        run.Steps.Single().ToolInvocation!.ResultCode.Should().Be(ToolResultCodes.ScopeMismatch);
        tool.ExecuteCallCount.Should().Be(0);
    }

    [Theory]
    [InlineData(AgentActionLevel.ExecuteLow, ToolResultCodes.ApprovalRequired)]
    [InlineData(AgentActionLevel.ExecuteProtected, ToolResultCodes.ApprovalRequired)]
    [InlineData(AgentActionLevel.Financial, ToolResultCodes.FinancialForbidden)]
    public async Task InvokeAsync_LevelAboveReadPrepare_Rejected_AndAudited(AgentActionLevel level, string expectedCode)
    {
        var run = RunningRun();
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs), Level = level };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, ExecutorId, "some_tool", $"{{\"VesselId\":{VesselId}}}", CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Rejected);
        outcome.ResultCode.Should().Be(expectedCode);
        // mi/05 decision 10 — every rejected attempt above Prepare is now audited (mi/03 deviation 1): an
        // already-closed failed step with the rejection code, never executed.
        run.Steps.Should().ContainSingle();
        run.Steps.Single().Status.Should().Be(AgentExecutionStatus.Failed);
        run.Steps.Single().ToolInvocation!.ResultCode.Should().Be(expectedCode);
        tool.ExecuteCallCount.Should().Be(0);
    }

    [Fact]
    public async Task InvokeAsync_RunNotRunning_Rejected_NoStepPersisted()
    {
        var run = AgentRunEntity.Create(OwnerUserId, VesselId); // still Created, never started
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, ExecutorId, "some_tool", $"{{\"VesselId\":{VesselId}}}", CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Rejected);
        outcome.ResultCode.Should().Be(ToolResultCodes.RunNotRunning);
        run.Steps.Should().BeEmpty();
    }

    [Fact]
    public async Task InvokeAsync_LeaseHeldByAnotherExecutor_Rejected_NoStepPersisted()
    {
        var run = RunningRun(executorId: "exec-1");
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, "exec-2", "some_tool", $"{{\"VesselId\":{VesselId}}}", CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Rejected);
        outcome.ResultCode.Should().Be(ToolResultCodes.LeaseNotHeld);
        run.Steps.Should().BeEmpty();
    }

    [Fact]
    public async Task InvokeAsync_ToolTimesOut_ClosesStep_ToolTimeout()
    {
        var run = RunningRun();
        var tool = new FakeAgentTool
        {
            Name = "some_tool", ArgumentsType = typeof(FakeToolArgs), Timeout = TimeSpan.FromMilliseconds(50),
            OnExecute = async (_, _, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; },
        };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, ExecutorId, "some_tool", $"{{\"VesselId\":{VesselId}}}", CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Error);
        outcome.ResultCode.Should().Be(ToolResultCodes.ToolTimeout);
        run.Steps.Single().Status.Should().Be(AgentExecutionStatus.Failed);
        run.Steps.Single().ResultCode.Should().Be(ToolResultCodes.ToolTimeout);
    }

    [Fact]
    public async Task InvokeAsync_ToolThrows_ClosesStep_ToolError()
    {
        var run = RunningRun();
        var tool = new FakeAgentTool
        {
            Name = "some_tool", ArgumentsType = typeof(FakeToolArgs),
            OnExecute = (_, _, _) => throw new InvalidOperationException("boom"),
        };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, ExecutorId, "some_tool", $"{{\"VesselId\":{VesselId}}}", CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Error);
        outcome.ResultCode.Should().Be(ToolResultCodes.ToolError);
        run.Steps.Single().ResultCode.Should().Be(ToolResultCodes.ToolError);
    }

    [Fact]
    public async Task InvokeAsync_Success_WritesExactlyOneToolInvocation_WithHash_NoRawArgumentsAnywhere()
    {
        var run = RunningRun();
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });
        var argumentsJson = $"{{\"VesselId\":{VesselId}}}";

        var outcome = await gateway.InvokeAsync(RunId, ExecutorId, "some_tool", argumentsJson, CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Success);
        outcome.ResultCode.Should().Be(ToolResultCodes.Ok);
        run.Steps.Should().ContainSingle();
        var invocation = run.Steps.Single().ToolInvocation;
        invocation.Should().NotBeNull();
        invocation!.ArgumentsHash.Should().Be(CanonicalJsonHasher.ComputeHash(argumentsJson));
        invocation.ArgumentsHash.Should().NotBe(argumentsJson);

        // ToolInvocationEntity has no raw-arguments field at all — assert no property name even suggests one.
        typeof(ToolInvocationEntity).GetProperties().Select(p => p.Name)
            .Should().NotContain(name => name.Contains("Argument") && !name.Contains("Hash"));
    }

    [Fact]
    public async Task InvokeAsync_LeaseJustExpired_Rejected_LeaseNotHeld()
    {
        var run = AgentRunEntity.Create(OwnerUserId, VesselId);
        run.Start(ExecutorId, DateTime.UtcNow.AddMinutes(-10), TimeSpan.FromMinutes(1)); // already expired
        var tool = new FakeAgentTool { Name = "some_tool", ArgumentsType = typeof(FakeToolArgs) };
        var gateway = BuildGateway(RepositoryWith(run), new[] { tool }, enabledNames: new[] { "some_tool" });

        var outcome = await gateway.InvokeAsync(
            RunId, ExecutorId, "some_tool", $"{{\"VesselId\":{VesselId}}}", CancellationToken.None);

        outcome.ResultCode.Should().Be(ToolResultCodes.LeaseNotHeld);
    }
}

public sealed record FakeToolArgs([property: JsonRequired] long VesselId);
