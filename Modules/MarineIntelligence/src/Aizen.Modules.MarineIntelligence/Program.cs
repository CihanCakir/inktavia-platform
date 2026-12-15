using Aizen.Core.AI.Abstraction.Prompts;
using Aizen.Core.AI.Extension;
using Aizen.Core.AI.Gateway.Extension;
using Aizen.Core.AI.Providers.Anthropic;
using Aizen.Core.AI.Providers.Ollama;
using Aizen.Core.Cache.Extension;
using Aizen.Core.Common.Extension;
using Aizen.Core.Data.Mongo.Extensions;
using Aizen.Core.Domain.Abstraction.Extension;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.InfoAccessor.Extensions;
using Aizen.Core.Infrastructure.UnitOfWork.Extension;
using Aizen.Core.Starter;
using Aizen.Modules.MarineIntelligence.Ai;
using Aizen.Modules.MarineIntelligence.Application;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Jobs;
using Aizen.Modules.MarineIntelligence.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

var builder = AizenApplicationBuilder.CreateBuilder(new AizenAppInfo
{
    Name = "MarineIntelligence",
    Type = AppType.Operation,
    TypeInclude = { AppType.Api, AppType.Worker },
}, args);

// PostgreSQL (EF Core + unit of work)
builder.Services.AddAizenUnitOfWork<MarineIntelligenceDbContext>(builder.Configuration, "MarineIntelligence", options =>
{
    options.UseMigration = true;
    options.MigrationAssembly = "Aizen.Modules.MarineIntelligence.Repository";
    options.MigrationsHistorySchema = MarineIntelligenceDbContext.SchemaName;
    options.UseLazyLoadingProxies = false;
});

builder.Services.AddAizenCache(builder.Configuration);
builder.Services.AddAizenMongo(builder.Configuration);
builder.Services.AddAizenInfoAccessor(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);

builder.Services
    .AddOptions()
    .Configure<ApplicationSettings>(builder.Configuration.GetSection(nameof(ApplicationSettings)));

builder.Services
    .AddMarineIntelligenceRepository(builder.Configuration)
    .AddMarineIntelligenceApplicationServices(builder.Configuration);

// marine-intelligence/02: Anthropic/Ollama behind the Core/AI gateway. AddMarineIntelligenceRepository above
// already replaced IAiInvocationRecorder with the persistent one; AddAizenAI below only TryAdds the log recorder,
// so the persistent one still wins regardless of call order (see Repository/DependencyInjection.cs).
// core-ai/02: provider construction (fail-fast config, the Ollama HttpClient timeout fix, the thinking-disabled
// decorator) moved into the Core/AI provider-registry packages; this host only selects providers by name.
builder.Services.AddAizenAI(builder.Configuration);
builder.Services.AddAizenAIGateway(builder.Configuration);
builder.Services.AddAizenAIChatClient();
builder.Services.AddAizenAIAnthropicProvider();
builder.Services.AddAizenAIOllamaProvider();
builder.Services.AddAizenAIPrompt(new PromptTemplate("mi.smoke", 1, "Reply with the single word OK in {{language}}."));
builder.Services.AddSingleton<SmokeRateLimiter>();

// marine-intelligence/04 — assessment run, service-request proposal and training-data capture.
builder.Services.AddAizenAIPrompt(new PromptTemplate(AssessmentPrompts.Id, AssessmentPrompts.Version, AssessmentPrompts.Text));
builder.Services.AddHostedService<AssessmentRunnerService>();
builder.Services.AddHostedService<AssessmentRecoverySweepService>();

builder.Services.AddAizenErrorLocalization(builder.Configuration, typeof(Program).Assembly);

var app = builder.Build();

// Applies pending EF Core migrations at startup.
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<MarineIntelligenceDbContext>();
    await dbContext.Database.MigrateAsync();
}

// Forces the provider registry to build the chat client now: a bad AizenAI:Gateway:Chat:Provider (anthropic
// without a key, or an unknown value) fails the pod at startup instead of on the first admin smoke call. Provider
// "none" resolves to NotConfiguredChatClient with no network activity.
app.Services.GetRequiredService<IChatClient>();

app.Run();
