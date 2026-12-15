using Aizen.Core.AI.Abstraction.Privacy;
using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Gateway;
using Aizen.Core.AI.Gateway.Extension;
using Aizen.Core.AI.Privacy;
using Aizen.Core.AI.Usage;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Aizen.Core.AI.Gateway.UnitTests;

/// <summary>
/// Covers <c>AddAizenAIChatClient()</c>'s no-arg overload (core-ai/02): selecting an <see cref="IAizenChatProvider"/>
/// registered in code by name from <c>AizenAI:Gateway:Chat:Provider</c>, with no assembly or type names in
/// configuration. Uses a fake provider so none of this needs a real vendor SDK — Core/AI stays free of one.
/// </summary>
public sealed class ChatProviderRegistryTests
{
    private sealed class FakeChatProvider : IAizenChatProvider
    {
        public required string Name { get; init; }
        public Func<AizenChatProviderContext, IChatClient>? OnCreate { get; init; }
        public IChatClient Create(AizenChatProviderContext context) => OnCreate?.Invoke(context) ?? new FakeChatClient();
    }

    private sealed class FakeChatClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")) { ModelId = "fake-model" });

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private static IServiceProvider BuildProvider(
        Dictionary<string, string?> chatConfig, params IAizenChatProvider[] providers)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(chatConfig).Build();
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ISensitiveDataRedactor, RegexSensitiveDataRedactor>()
            .AddSingleton<IAiInvocationRecorder, LoggingRecorderStub>()
            .AddSingleton(Options.Create(new AizenAiOptions()))
            .AddSingleton<IAiCostCalculator>(sp => new AiCostCalculator(sp.GetRequiredService<IOptions<AizenAiOptions>>()))
            .AddSingleton<IAiBudgetGuard>(sp => new AiBudgetGuard(
                new InMemoryAiSpendStore(), TimeProvider.System, sp.GetRequiredService<IOptions<AizenAiOptions>>()));
        foreach (var provider in providers) services.AddSingleton(provider);
        services.AddAizenAIGateway(configuration);
        services.AddAizenAIChatClient();
        return services.BuildServiceProvider();
    }

    private sealed class LoggingRecorderStub : IAiInvocationRecorder
    {
        public Task RecordAsync(AiInvocationRecord record, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Theory]
    [InlineData("none")]
    [InlineData("")]
    [InlineData(null)]
    public void NoneOrEmptyProvider_ResolvesWithoutThrowing_NoProviderRegistrationNeeded(string? providerValue)
    {
        // ModelId still needs the "none" placeholder here: AizenGatewayChatClient's constructor requires a
        // non-empty ModelId unconditionally, even when the provider is "none" and will never be called — this
        // mirrors the real appsettings convention, not a special case of this test.
        var sp = BuildProvider(new Dictionary<string, string?>
        {
            ["AizenAI:Gateway:Chat:Provider"] = providerValue,
            ["AizenAI:Gateway:Chat:ModelId"] = "none",
        });

        var act = () => sp.GetRequiredService<IChatClient>();

        act.Should().NotThrow();
    }

    // "Calling the none-provider client records one failed, cost-null ledger row" is a gateway *wiring* behaviour
    // (AizenGatewayChatClient + NotConfiguredChatClient), not provider *selection* — that test stays in MI
    // alongside the rest of the wiring tests (GatewayWiringTests / NoneProviderGatewayTests), unchanged by this
    // move except for its two types' new namespaces.

    [Fact]
    public void UnknownProviderName_Throws_ListingRegisteredNamesPlusNone()
    {
        var sp = BuildProvider(
            new Dictionary<string, string?>
            {
                ["AizenAI:Gateway:Chat:Provider"] = "bogus",
                ["AizenAI:Gateway:Chat:ModelId"] = "some-model",
            },
            new FakeChatProvider { Name = "alpha" },
            new FakeChatProvider { Name = "beta" });

        var act = () => sp.GetRequiredService<IChatClient>();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*bogus*")
            .Where(e => e.Message.Contains("\"none\"") && e.Message.Contains("\"alpha\"") && e.Message.Contains("\"beta\""));
    }

    [Fact]
    public void ModelIdEmpty_Rejected()
    {
        var sp = BuildProvider(
            new Dictionary<string, string?>
            {
                ["AizenAI:Gateway:Chat:Provider"] = "alpha",
                ["AizenAI:Gateway:Chat:ModelId"] = "",
            },
            new FakeChatProvider { Name = "alpha" });

        var act = () => sp.GetRequiredService<IChatClient>();

        act.Should().Throw<InvalidOperationException>().WithMessage("*ModelId*");
    }

    [Fact]
    public void ModelIdStillThePlaceholderNone_Rejected()
    {
        var sp = BuildProvider(
            new Dictionary<string, string?>
            {
                ["AizenAI:Gateway:Chat:Provider"] = "alpha",
                ["AizenAI:Gateway:Chat:ModelId"] = "none",
            },
            new FakeChatProvider { Name = "alpha" });

        var act = () => sp.GetRequiredService<IChatClient>();

        act.Should().Throw<InvalidOperationException>().WithMessage("*ModelId*");
    }

    [Theory]
    [InlineData("Alpha")]
    [InlineData("ALPHA")]
    [InlineData("alpha")]
    public void ProviderNameMatch_IsCaseInsensitive(string configuredName)
    {
        AizenChatProviderContext? capturedContext = null;
        var sp = BuildProvider(
            new Dictionary<string, string?>
            {
                ["AizenAI:Gateway:Chat:Provider"] = configuredName,
                ["AizenAI:Gateway:Chat:ModelId"] = "some-model",
            },
            new FakeChatProvider { Name = "alpha", OnCreate = ctx => { capturedContext = ctx; return new FakeChatClient(); } });

        var act = () => sp.GetRequiredService<IChatClient>();

        act.Should().NotThrow();
        capturedContext.Should().NotBeNull();
        capturedContext!.ModelId.Should().Be("some-model");
    }

    [Fact]
    public void ProviderSection_IsAizenAIProvidersPlusRegisteredProviderName()
    {
        IConfiguration? capturedSection = null;
        var sp = BuildProvider(
            new Dictionary<string, string?>
            {
                ["AizenAI:Gateway:Chat:Provider"] = "alpha",
                ["AizenAI:Gateway:Chat:ModelId"] = "some-model",
                ["AizenAI:Providers:alpha:SomeKey"] = "some-value",
            },
            new FakeChatProvider { Name = "alpha", OnCreate = ctx => { capturedSection = ctx.ProviderSection; return new FakeChatClient(); } });

        sp.GetRequiredService<IChatClient>();

        capturedSection.Should().NotBeNull();
        capturedSection!["SomeKey"].Should().Be("some-value");
    }
}
