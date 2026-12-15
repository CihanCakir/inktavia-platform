using Microsoft.Extensions.AI;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

/// <summary>Returns one scripted response per call, in order. Never makes a network call. Records every
/// message it was asked to send, for redaction/injection assertions.</summary>
public sealed class ScriptedChatClient : IChatClient
{
    private readonly Queue<Func<ChatResponse>> _responses = new();

    public List<IReadOnlyList<ChatMessage>> ReceivedMessages { get; } = new();
    public string ModelId { get; set; } = "fake-model";
    public int CallCount { get; private set; }

    public void EnqueueText(string text) => _responses.Enqueue(() => new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { ModelId = ModelId });

    public void EnqueueCustom(ChatResponse response) => _responses.Enqueue(() => response);

    public void EnqueueThrow(Exception ex) => _responses.Enqueue(() => throw ex);

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ReceivedMessages.Add(messages.ToList());
        CallCount++;
        if (_responses.Count == 0)
            throw new InvalidOperationException("ScriptedChatClient: no more scripted responses.");
        return Task.FromResult(_responses.Dequeue()());
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Not used by these tests.");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
