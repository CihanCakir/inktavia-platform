namespace Aizen.Core.AI.Abstraction.Providers;

/// <summary>Thrown by <c>NotConfiguredChatClient</c> when no provider is configured. No network call is made.</summary>
public sealed class AiProviderNotConfiguredException : InvalidOperationException
{
    public AiProviderNotConfiguredException(string message) : base(message)
    {
    }
}
