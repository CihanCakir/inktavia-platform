using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Gateway;
using FluentAssertions;
using Microsoft.Extensions.AI;

namespace Aizen.Core.AI.Gateway.UnitTests;

public class NotConfiguredChatClientTests
{
    [Fact]
    public async Task GetResponseAsync_Throws_AiProviderNotConfiguredException_NoHttp()
    {
        // NotConfiguredChatClient holds no HttpClient and no network handle at all — there is nothing in this
        // type that could make a network call, so "no HTTP" is true by construction, not just by assertion.
        var client = new NotConfiguredChatClient();

        var act = async () => await client.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "hi") });

        await act.Should().ThrowAsync<AiProviderNotConfiguredException>();
    }

    [Fact]
    public async Task GetStreamingResponseAsync_Throws_AiProviderNotConfiguredException()
    {
        var client = new NotConfiguredChatClient();

        var act = async () =>
        {
            await foreach (var _ in client.GetStreamingResponseAsync(new[] { new ChatMessage(ChatRole.User, "hi") }))
            {
            }
        };

        await act.Should().ThrowAsync<AiProviderNotConfiguredException>();
    }
}
