using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Providers.Ollama;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OllamaSharp;

namespace Aizen.Core.AI.Gateway.UnitTests;

public sealed class OllamaChatProviderTests
{
    private static AizenChatProviderContext Context(Dictionary<string, string?> providerConfig, string modelId = "qwen3:8b")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(providerConfig).Build();
        return new AizenChatProviderContext(modelId, configuration, new ServiceCollection().BuildServiceProvider());
    }

    [Fact]
    public void Name_IsLowerCaseOllama()
    {
        new OllamaChatProvider().Name.Should().Be("ollama");
    }

    [Fact]
    public void Create_InvalidEndpoint_Throws()
    {
        var provider = new OllamaChatProvider();
        var context = Context(new Dictionary<string, string?> { ["Endpoint"] = "not a uri" });

        var act = () => provider.Create(context);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Endpoint*");
    }

    [Fact]
    public void Create_RelativeEndpoint_Throws()
    {
        var provider = new OllamaChatProvider();
        var context = Context(new Dictionary<string, string?> { ["Endpoint"] = "/relative/path" });

        var act = () => provider.Create(context);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Endpoint*");
    }

    [Fact]
    public void Create_NonHttpScheme_Throws()
    {
        var provider = new OllamaChatProvider();
        var context = Context(new Dictionary<string, string?> { ["Endpoint"] = "ftp://localhost:11434" });

        var act = () => provider.Create(context);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Endpoint*");
    }

    [Fact]
    public void Create_NoEndpointConfigured_DefaultsToLocalhost()
    {
        var provider = new OllamaChatProvider();
        var context = Context(new Dictionary<string, string?>());

        var act = () => provider.Create(context);

        act.Should().NotThrow();
    }

    [Fact]
    public void Create_DefaultDisableThinking_WrapsInThinkingDisabledDecorator()
    {
        var provider = new OllamaChatProvider();
        var context = Context(new Dictionary<string, string?>());

        var client = provider.Create(context);

        client.Should().BeAssignableTo<DelegatingChatClient>();
    }

    [Fact]
    public void Create_DisableThinkingFalse_ReturnsRawOllamaClient_NoDecorator()
    {
        var provider = new OllamaChatProvider();
        var context = Context(new Dictionary<string, string?> { ["DisableThinking"] = "false" });

        var client = provider.Create(context);

        client.Should().BeOfType<OllamaApiClient>();
    }

    [Fact]
    public void Create_InvalidDisableThinking_Throws()
    {
        var provider = new OllamaChatProvider();
        var context = Context(new Dictionary<string, string?> { ["DisableThinking"] = "not-a-bool" });

        var act = () => provider.Create(context);

        act.Should().Throw<InvalidOperationException>().WithMessage("*DisableThinking*");
    }

    // The infinite-HttpClient-timeout behaviour this provider relies on (so the gateway's own CancelAfter is the
    // only thing that can ever cancel a call) is proven end-to-end by OllamaTimeoutTests, against a hung server —
    // OllamaApiClient does not expose its HttpClient publicly, so there is nothing more specific to assert here.
}
