using Aizen.Core.AI.Abstraction.Prompts;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Prompts;
using Aizen.Core.AI.Usage;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.MarineIntelligence.Application.Commands.AiSmoke;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

public class SendAiSmokeCommandHandlerTests
{
    private static SendAiSmokeCommandHandler BuildHandler(FakeChatClient chatClient)
    {
        var catalog = new InMemoryPromptCatalog(new[] { new PromptTemplate("mi.smoke", 1, "Reply with the single word OK in {{language}}.") });
        var aiOptions = new AizenAiOptions();
        aiOptions.Pricing.Add(new ModelPrice
        {
            ModelId = chatClient.ModelId, InputPerMillionUsd = 0.10m, OutputPerMillionUsd = 0.50m,
            PricingVersion = "anthropic-2026-11-26",
        });
        var costs = new AiCostCalculator(Options.Create(aiOptions));

        var info = Substitute.For<IAizenInfoAccessor>();
        info.UserInfoAccessor.UserInfo.Returns(new AizenUserInfo { UserId = 99 });

        return new SendAiSmokeCommandHandler(chatClient, catalog, costs, info);
    }

    [Fact]
    public async Task Handle_SendsThreePrompts_OneResultPerLanguage_WithUniqueInvocationIds()
    {
        var chatClient = new FakeChatClient { ModelId = "claude-haiku-5-5", InputTokens = 12, OutputTokens = 3 };
        var handler = BuildHandler(chatClient);

        var results = await handler.Handle(new SendAiSmokeCommand(), CancellationToken.None);

        results.Should().HaveCount(3);
        results!.Select(r => r.Language).Should().BeEquivalentTo(new[] { "tr", "en", "ar" });
        results.Select(r => r.InvocationId).Should().OnlyHaveUniqueItems();
        results.Should().OnlyContain(r => r.ModelId == "claude-haiku-5-5");
        results.Should().OnlyContain(r => r.InputTokens == 12 && r.OutputTokens == 3);
        results.Should().OnlyContain(r => r.CostUsd > 0);
        results.Should().OnlyContain(r => r.Outcome == "Succeeded");
        chatClient.ReceivedMessages.Should().HaveCount(3);
    }

    [Fact]
    public async Task Handle_SendsNoPromptOrAnswerText_IntoTheResultDto()
    {
        var chatClient = new FakeChatClient { ModelId = "claude-haiku-5-5" };
        var handler = BuildHandler(chatClient);

        var results = await handler.Handle(new SendAiSmokeCommand(), CancellationToken.None);

        // The DTO only has metadata fields — there is no property that could carry prompt or answer text.
        typeof(AiSmokeResultDto).GetProperties().Select(p => p.Name).Should().BeEquivalentTo(new[]
        {
            nameof(AiSmokeResultDto.Language), nameof(AiSmokeResultDto.ModelId), nameof(AiSmokeResultDto.LatencyMs),
            nameof(AiSmokeResultDto.InputTokens), nameof(AiSmokeResultDto.OutputTokens), nameof(AiSmokeResultDto.CostUsd),
            nameof(AiSmokeResultDto.Outcome), nameof(AiSmokeResultDto.InvocationId),
        });
    }
}
