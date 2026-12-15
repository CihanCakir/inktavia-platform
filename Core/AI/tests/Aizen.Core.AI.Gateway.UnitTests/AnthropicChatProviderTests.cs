using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Providers.Anthropic;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Core.AI.Gateway.UnitTests;

public sealed class AnthropicChatProviderTests
{
    private static AizenChatProviderContext Context(Dictionary<string, string?> providerConfig, string modelId = "claude-haiku-5-5")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(providerConfig).Build();
        return new AizenChatProviderContext(modelId, configuration, new ServiceCollection().BuildServiceProvider());
    }

    [Fact]
    public void Name_IsLowerCaseAnthropic()
    {
        new AnthropicChatProvider().Name.Should().Be("anthropic");
    }

    [Fact]
    public void Create_MissingApiKey_Throws_ClearMessage()
    {
        var provider = new AnthropicChatProvider();
        var context = Context(new Dictionary<string, string?>());

        var act = () => provider.Create(context);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*AizenAI:Providers:Anthropic:ApiKey*")
            .Where(e => e.Message.Contains("AizenAI:Gateway:Chat:Provider back to \"none\""));
    }

    [Fact]
    public void Create_WithApiKey_Succeeds()
    {
        var provider = new AnthropicChatProvider();
        var context = Context(new Dictionary<string, string?> { ["ApiKey"] = "sk-fake-not-real" });

        var act = () => provider.Create(context);

        act.Should().NotThrow();
    }

    [Fact]
    public void Create_InvalidMaxOutputTokens_Throws()
    {
        var provider = new AnthropicChatProvider();
        var context = Context(new Dictionary<string, string?> { ["ApiKey"] = "sk-fake", ["MaxOutputTokens"] = "not-a-number" });

        var act = () => provider.Create(context);

        act.Should().Throw<InvalidOperationException>().WithMessage("*MaxOutputTokens*");
    }
}
