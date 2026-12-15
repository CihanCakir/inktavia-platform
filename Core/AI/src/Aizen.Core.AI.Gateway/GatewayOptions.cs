namespace Aizen.Core.AI.Gateway;

/// <summary>Bound from <c>AizenAI:Gateway</c>. Model ids live here, never in code.</summary>
public sealed class GatewayOptions
{
    public const string SectionName = "AizenAI:Gateway";

    public ChatModelOptions Chat { get; set; } = new();
    public EmbeddingModelOptions Embedding { get; set; } = new();
}

public sealed class ChatModelOptions
{
    /// <summary>Label recorded with each call, for example "anthropic" or "azure-openai".</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Model id sent to the provider and recorded; also the key into the pricing table.</summary>
    public string ModelId { get; set; } = string.Empty;

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Redact personal data from outgoing text (P2 data must not leave unmasked; see MI A15).</summary>
    public bool RedactInput { get; set; } = true;
}

public sealed class EmbeddingModelOptions
{
    public string Provider { get; set; } = string.Empty;
    public string ModelId { get; set; } = string.Empty;
    public int Dimensions { get; set; }
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>For e5-style models, for example "query: ". Empty for models that need none (bge-m3).</summary>
    public string QueryPrefix { get; set; } = string.Empty;

    /// <summary>For e5-style models, for example "passage: ".</summary>
    public string DocumentPrefix { get; set; } = string.Empty;
}
