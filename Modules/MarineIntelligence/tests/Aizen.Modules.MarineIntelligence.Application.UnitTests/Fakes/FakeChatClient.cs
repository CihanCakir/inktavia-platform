using Microsoft.Extensions.AI;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

/// <summary>Never makes a network call. Records every message it was asked to send, for redaction assertions.</summary>
public sealed class FakeChatClient : IChatClient
{
    public List<IReadOnlyList<ChatMessage>> ReceivedMessages { get; } = new();

    public string ModelId { get; set; } = "fake-model";
    public long InputTokens { get; set; } = 10;
    public long OutputTokens { get; set; } = 2;
    public Exception? ThrowOnNextCall { get; set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ReceivedMessages.Add(messages.ToList());
        if (ThrowOnNextCall is { } ex)
        {
            ThrowOnNextCall = null;
            throw ex;
        }

        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, "OK"))
        {
            ModelId = ModelId,
            Usage = new UsageDetails { InputTokenCount = InputTokens, OutputTokenCount = OutputTokens },
        };
        return Task.FromResult(response);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Not used by these tests.");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
