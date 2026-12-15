using Aizen.Core.AI.Abstraction.Embeddings;
using Aizen.Core.AI.Abstraction.Evaluation;
using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Prompts;
using Aizen.Core.AI.Abstraction.Retrieval;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Evaluation;
using Aizen.Core.AI.Extension;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Aizen.Core.AI.UnitTests;

public sealed class EvaluationAndRegistrationTests
{
    private const string Collection = "marine-manuals";

    private static ServiceProvider Build(IDictionary<string, string?>? settings = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? new Dictionary<string, string?>()).Build();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddAizenAI(configuration).AddAizenAIInMemoryKnowledgeIndex();
        services.AddAizenAIPrompt(new PromptTemplate("mi.answer", 1, "{{question}}"));
        services.AddSingleton<IAizenEmbeddingService>(new HashingEmbeddingService());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    [Fact]
    public void Registers_every_service_and_binds_the_section()
    {
        using var provider = Build(new Dictionary<string, string?>
        {
            ["AizenAI:Retrieval:TopK"] = "7",
            ["AizenAI:Budget:PerRunLimitUsd"] = "0.25",
            ["AizenAI:Pricing:0:ModelId"] = "m",
            ["AizenAI:Pricing:0:InputPerMillionUsd"] = "1",
            ["AizenAI:Pricing:0:OutputPerMillionUsd"] = "2",
            ["AizenAI:Pricing:0:PricingVersion"] = "v1",
        });
        using var scope = provider.CreateScope();

        var options = provider.GetRequiredService<IOptions<AizenAiOptions>>().Value;
        options.Retrieval.TopK.Should().Be(7);
        options.Budget.PerRunLimitUsd.Should().Be(0.25m);
        provider.GetRequiredService<IAiCostCalculator>().Calculate("m", 1_000_000, 1_000_000)!.Usd.Should().Be(3m);
        provider.GetRequiredService<IPromptCatalog>().GetLatest("mi.answer").Version.Should().Be(1);
        scope.ServiceProvider.GetRequiredService<IKnowledgeRetriever>().Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<IKnowledgeIngestionService>().Should().NotBeNull();
        provider.GetRequiredService<IAiInvocationRecorder>().Should().NotBeNull();
    }

    [Fact]
    public async Task Evaluator_reports_recall_mrr_and_no_answer_accuracy()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();
        var ingestion = scope.ServiceProvider.GetRequiredService<IKnowledgeIngestionService>();
        foreach (var (key, title, text) in new[]
                 {
                     ("m:impeller", "Impeller", "Deniz suyu pompası impeller değişimi her sezon yapılır."),
                     ("m:anode", "Anot", "Çinko anot korozyona karşı korur, yarısı eriyince değişir."),
                     ("m:oil", "Motor yağı", "Motor yağı ve yağ filtresi 100 saatte bir değişir."),
                 })
        {
            await ingestion.IngestAsync(new KnowledgeDocumentInput(Collection, key, title, text, "tr", KnowledgeAccess.Public), default);
        }

        var cases = new[]
        {
            new RetrievalEvalCase("q1", Collection, "impeller ne zaman değişir", new[] { "m:impeller" }, RetrievalScope.PublicOnly),
            new RetrievalEvalCase("q2", Collection, "yağ filtresi", new[] { "m:oil" }, RetrievalScope.PublicOnly),
            new RetrievalEvalCase("q3", Collection, "gelcoat çizik", new[] { "m:hull" }, RetrievalScope.PublicOnly),
            new RetrievalEvalCase("q4", Collection, "spinnaker katlama", Array.Empty<string>(), RetrievalScope.PublicOnly),
        };

        var report = await provider.GetRequiredService<RetrievalEvaluator>()
            .EvaluateAsync(scope.ServiceProvider.GetRequiredService<IKnowledgeRetriever>(), cases, 3, default);

        report.CaseCount.Should().Be(4);
        report.RecallAtK.Should().BeApproximately(2.0 / 3, 1e-9);
        report.MeanReciprocalRank.Should().BeApproximately(2.0 / 3, 1e-9);
        report.NoAnswerAccuracy.Should().Be(1.0);
        report.Cases.Single(c => c.Id == "q3").EvidenceCorrect.Should().BeFalse();
        report.P95Latency.Should().BeGreaterThanOrEqualTo(report.P50Latency);
    }
}
