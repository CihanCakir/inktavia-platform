using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;
using Aizen.Modules.MarineIntelligence.Application.Approval;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Aizen.Modules.MarineIntelligence.Repository.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

/// <summary>Wires a real (InMemory) db + a real AgentRunRepository/ToolGateway/ToolRegistry/AssessmentOutputValidator
/// against a fake vessel-context tool, a fake SR remote call (mi/05) and a scripted chat client — everything an
/// <see cref="AssessmentExecutor"/> test needs, without a network call or a real ReferenceData/Vessel/SR dependency.</summary>
public sealed class AssessmentExecutorHarness
{
    public MarineIntelligenceDbContext Db { get; }
    public AgentRunRepository RunRepository { get; }
    public ScriptedChatClient ChatClient { get; } = new();
    public FakeServiceCategoryCatalog Categories { get; } = new();
    public StaticOptionsMonitor<SafetyOptions> SafetyOptionsMonitor { get; } = new(new SafetyOptions());
    public FakeAgentTool VesselContextTool { get; }
    public IMarineIntelligenceServiceRequestRemoteCall ServiceRequestRemoteCall { get; } =
        Substitute.For<IMarineIntelligenceServiceRequestRemoteCall>();
    public CreateServiceRequestTool CreateServiceRequestTool { get; }
    public ToolGateway Gateway { get; }
    public AssessmentOptions Options { get; }
    public ApprovalOptions ApprovalOptions { get; }
    public AssessmentExecutor Executor { get; }

    public AssessmentExecutorHarness(
        AssessmentOptions? options = null,
        Func<ToolExecutionContext, object, CancellationToken, Task<ToolOutcome>>? vesselContextBehavior = null,
        Microsoft.Extensions.AI.IChatClient? chatClientOverride = null,
        ApprovalOptions? approvalOptions = null)
    {
        Options = options ?? new AssessmentOptions { MaxSteps = 6, Deadline = TimeSpan.FromMinutes(3), Lease = TimeSpan.FromMinutes(2) };
        ApprovalOptions = approvalOptions ?? new ApprovalOptions
        {
            Window = TimeSpan.FromHours(72), GrantTtl = TimeSpan.FromMinutes(10),
            ActionLease = TimeSpan.FromMinutes(2), MaxReconciliationAttempts = 3,
            CreateServiceRequestTimeout = TimeSpan.FromSeconds(15), CallerSecret = "test-secret",
        };

        Db = new MarineIntelligenceDbContext(new DbContextOptionsBuilder<MarineIntelligenceDbContext>()
            .UseInMemoryDatabase($"mi-assessment-{Guid.NewGuid():N}").Options);
        RunRepository = new AgentRunRepository(Db);
        var uow = new RealDbUnitOfWork(Db);

        VesselContextTool = new FakeAgentTool
        {
            Name = "get_vessel_context",
            Level = AgentActionLevel.Read,
            ArgumentsType = typeof(GetVesselContextArgs),
            OnExecute = vesselContextBehavior ?? DefaultVesselContext,
        };
        CreateServiceRequestTool = new CreateServiceRequestTool(ServiceRequestRemoteCall, ApprovalOptions.ToOptionsMonitor());

        var registry = new ToolRegistry(new[] { VesselContextTool, (IAgentTool)CreateServiceRequestTool }, EmptyConfiguration());
        Gateway = new ToolGateway(RunRepository, registry, Db, uow, TimeProvider.System);
        var outputValidator = new AssessmentOutputValidator(Categories);
        var safetyPolicy = new SafetyPolicy(SafetyOptionsMonitor);

        Executor = new AssessmentExecutor(
            RunRepository, Db, uow, Gateway, registry, chatClientOverride ?? ChatClient, new Aizen.Core.AI.Prompts.InMemoryPromptCatalog(
                new[] { new Aizen.Core.AI.Abstraction.Prompts.PromptTemplate(AssessmentPrompts.Id, AssessmentPrompts.Version, AssessmentPrompts.Text) }),
            outputValidator, Categories, safetyPolicy, TimeProvider.System, Options.ToOptionsWrapper(), ApprovalOptions.ToOptionsWrapper());
    }

    private static Task<ToolOutcome> DefaultVesselContext(ToolExecutionContext ctx, object args, CancellationToken ct)
    {
        var payload = System.Text.Json.JsonDocument.Parse("""{"vesselId":1,"vesselTypeCode":"SAILBOAT","engines":[]}""").RootElement;
        return Task.FromResult(new ToolOutcome(ToolOutcomeStatus.Success, ToolResultCodes.Ok, payload));
    }

    private static Microsoft.Extensions.Configuration.IConfiguration EmptyConfiguration()
        => new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
}

internal static class OptionsExtensions
{
    public static IOptions<AssessmentOptions> ToOptionsWrapper(this AssessmentOptions options) => Options.Create(options);
    public static IOptions<ApprovalOptions> ToOptionsWrapper(this ApprovalOptions options) => Options.Create(options);
    public static IOptionsMonitor<ApprovalOptions> ToOptionsMonitor(this ApprovalOptions options) => new StaticOptionsMonitor<ApprovalOptions>(options);
}
