using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Providers.Ollama;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit.Abstractions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>
/// Live Ollama test (marine-intelligence/04 DoD #3): three real calls (TR, EN, AR) through the same
/// AssessmentExecutor the rest of this file's tests exercise with a scripted client, now against a real local
/// qwen3:8b. Checks shape (schema-valid output, a category from the real list, within the deadline), not
/// accuracy — accuracy is the later eval-runner spec's job. Skipped by default: needs Ollama installed and the
/// model pulled. Run: AIZEN_AI_LIVE_OLLAMA=1, same convention as OllamaLiveSmokeTests.
/// </summary>
public sealed class AssessmentLiveOllamaTests
{
    private readonly ITestOutputHelper _output;

    public AssessmentLiveOllamaTests(ITestOutputHelper output) => _output = output;

    // The real SERVICE_PROVIDER_CATEGORY codes (ReferenceData's lookup-items.json seed) — this test has no real
    // ReferenceData running, so the fake catalog mirrors the actual production seed instead of an arbitrary set.
    private static readonly string[] RealCategoryCodes =
    {
        "MOTOR_MAINTENANCE", "BOAT_CLEANING", "FOOD_AND_BEVERAGE", "FUEL_SUPPORT", "ELECTRICAL_SERVICE",
        "INTERIOR_CLEANING", "EMERGENCY_REPAIR", "MARINA_SUPPORT", "PAINTING_POLISHING", "WINTERIZATION",
        "HULL_MAINTENANCE", "RIGGING_SAILS", "UPHOLSTERY", "CONCIERGE_SUPPORT", "CARGODRY_SUPPLY",
    };

    [SkippableTheory]
    [InlineData("tr", "Motorum rölantide tuhaf bir ses çıkarıyor, bir mekanik lazım mı bilmiyorum.")]
    [InlineData("en", "My engine makes a strange noise when idling, not sure if I need a mechanic.")]
    [InlineData("ar", "محركي يصدر صوتًا غريبًا عند التباطؤ، لا أعرف إذا كنت أحتاج إلى فني.")]
    public async Task RealOllamaCall_ProducesSchemaValidAssessment_WithARealCategory_WithinDeadline(
        string language, string ownerText)
    {
        var liveEnabled = Environment.GetEnvironmentVariable("AIZEN_AI_LIVE_OLLAMA") == "1";
        Skip.IfNot(liveEnabled,
            "Set AIZEN_AI_LIVE_OLLAMA=1 to run this against a local Ollama server. Requires Ollama installed and " +
            "`ollama pull qwen3:8b`. Skipped by default: no network call, no Ollama install here.");

        var endpoint = Environment.GetEnvironmentVariable("AizenAI__Providers__Ollama__Endpoint") ?? "http://localhost:11434";
        var modelId = Environment.GetEnvironmentVariable("AizenAI__Gateway__Chat__ModelId") ?? "qwen3:8b";

        var providerConfiguration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Endpoint"] = endpoint }).Build();
        var chatClient = new OllamaChatProvider().Create(
            new AizenChatProviderContext(modelId, providerConfiguration, new ServiceCollection().BuildServiceProvider()));

        var options = new Assessment.AssessmentOptions
        {
            MaxSteps = 6, Deadline = TimeSpan.FromMinutes(2), Lease = TimeSpan.FromMinutes(2),
        };
        var harness = new AssessmentExecutorHarness(options, chatClientOverride: chatClient);
        // FakeServiceCategoryCatalog seeds two placeholder codes by default — clear them so the model is only
        // ever shown (and only ever validated against) the real ReferenceData seed above.
        harness.Categories.Codes.Clear();
        foreach (var code in RealCategoryCodes) harness.Categories.Codes.Add(code);

        var run = AgentRunEntity.Create(ownerUserId: 42, vesselId: 1, options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, language, ownerText);
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var outcome = await harness.Executor.ExecuteAsync(run.Id, "live-ollama-test", CancellationToken.None);
        watch.Stop();
        _output.WriteLine($"{language}: outcome={outcome}, elapsed={watch.ElapsedMilliseconds}ms");

        // mi/05 decision 1: the assessment phase now ends at AwaitingApproval, not Succeeded — Succeeded is
        // reached later, only after an approved SR create.
        outcome.Should().BeOneOf(Assessment.AssessmentExecutionOutcome.AwaitingApproval, Assessment.AssessmentExecutionOutcome.AwaitingUserInput);
        watch.Elapsed.Should().BeLessThanOrEqualTo(options.Deadline + TimeSpan.FromSeconds(5));

        if (outcome == Assessment.AssessmentExecutionOutcome.AwaitingApproval)
        {
            var assessment = harness.Db.Assessments.Single(a => a.RunId == run.Id);
            assessment.Proposal.ServiceCategoryCode.Should().BeOneOf(RealCategoryCodes);
            _output.WriteLine($"  category={assessment.Proposal.ServiceCategoryCode}, safety={assessment.SafetyLevel}");
        }
    }

    /// <summary>
    /// marine-intelligence/05 DoD #3: start → assessment (real Ollama) → AwaitingApproval → approve → SR
    /// created and Open. The SR module is not locally runnable in this environment (would need a full
    /// Vessel+ServiceRequest+Postgres cluster), so the approval phase's remote call is a recorded fake
    /// returning 200/Open — everything else (the assessment itself, the grant, the hash check, the run
    /// transitions) is real.
    /// </summary>
    [SkippableFact]
    public async Task RealOllamaCall_ThenApprove_ProducesASucceededRun_WithARecordedFakeServiceRequestCreate()
    {
        var liveEnabled = Environment.GetEnvironmentVariable("AIZEN_AI_LIVE_OLLAMA") == "1";
        Skip.IfNot(liveEnabled,
            "Set AIZEN_AI_LIVE_OLLAMA=1 to run this against a local Ollama server. Requires Ollama installed and " +
            "`ollama pull qwen3:8b`. Skipped by default: no network call, no Ollama install here.");

        var endpoint = Environment.GetEnvironmentVariable("AizenAI__Providers__Ollama__Endpoint") ?? "http://localhost:11434";
        var modelId = Environment.GetEnvironmentVariable("AizenAI__Gateway__Chat__ModelId") ?? "qwen3:8b";
        var providerConfiguration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Endpoint"] = endpoint }).Build();
        var chatClient = new OllamaChatProvider().Create(
            new AizenChatProviderContext(modelId, providerConfiguration, new ServiceCollection().BuildServiceProvider()));

        var options = new Assessment.AssessmentOptions { MaxSteps = 6, Deadline = TimeSpan.FromMinutes(2), Lease = TimeSpan.FromMinutes(2) };
        var harness = new AssessmentExecutorHarness(options, chatClientOverride: chatClient);
        harness.Categories.Codes.Clear();
        foreach (var code in RealCategoryCodes) harness.Categories.Codes.Add(code);

        var run = AgentRunEntity.Create(ownerUserId: 42, vesselId: 1, options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(
            run.Id, "en", "My engine makes a strange noise when idling, not sure if I need a mechanic.");
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        var assessOutcome = await harness.Executor.ExecuteAsync(run.Id, "live-ollama-test", CancellationToken.None);
        _output.WriteLine($"assessment outcome={assessOutcome}");
        Skip.IfNot(assessOutcome == Assessment.AssessmentExecutionOutcome.AwaitingApproval,
            "The model asked a clarification question for this owner text — not a failure, just not the path this test drives end-to-end.");

        var approveHandler = new Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal.ApproveProposalCommandHandler(
            harness.RunRepository, harness.Db, new NoOpQueue(), harness.ApprovalOptions.ToOptionsWrapper(), TimeProvider.System);
        await approveHandler.Handle(
            new Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal.ApproveProposalCommand(
                run.OwnerUserId, run.Id, 1),
            CancellationToken.None);

        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(),
                Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new Refit.ApiResponse<Abstraction.RemoteCall.Responses.CreateMarineIntelligenceServiceRequestRemoteCallResponse>(
                new HttpResponseMessage(System.Net.HttpStatusCode.OK),
                new Abstraction.RemoteCall.Responses.CreateMarineIntelligenceServiceRequestRemoteCallResponse(123456, "Open"),
                new Refit.RefitSettings()));

        var approvalOutcome = await harness.Executor.ExecuteAsync(run.Id, "live-ollama-test", CancellationToken.None);
        _output.WriteLine($"approval outcome={approvalOutcome}");

        approvalOutcome.Should().Be(Assessment.AssessmentExecutionOutcome.Succeeded);
        var finishedRun = await harness.RunRepository.GetForExecutionAsync(run.Id, CancellationToken.None);
        finishedRun!.Status.Should().Be(Abstraction.Enum.AgentRunStatus.Succeeded);
        harness.Db.Assessments.Single(a => a.RunId == run.Id).ServiceRequestId.Should().Be(123456);
    }

    private sealed class NoOpQueue : Assessment.IAssessmentRunQueue
    {
        public void Enqueue(long runId)
        {
        }
    }
}
