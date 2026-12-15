using Aizen.Core.AI.Abstraction.Embeddings;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Text;
using Microsoft.Extensions.Options;

namespace Aizen.Core.AI.UnitTests;

/// <summary>
/// Deterministic offline embedding: hashed bag of folded words, L2-normalised. Texts that share words are close,
/// which is enough to test the pipeline without a model.
/// </summary>
internal sealed class HashingEmbeddingService : IAizenEmbeddingService
{
    public HashingEmbeddingService(string modelId = "test-hash-64", int dimensions = 64)
    {
        ModelId = modelId;
        Dimensions = dimensions;
    }

    public string ModelId { get; }
    public int Dimensions { get; }
    public int Calls { get; private set; }
    public List<(string Text, EmbeddingPurpose Purpose)> Inputs { get; } = new();

    public Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedAsync(
        IReadOnlyList<string> texts, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        Calls++;
        IReadOnlyList<ReadOnlyMemory<float>> vectors = texts.Select(t =>
        {
            Inputs.Add((t, purpose));
            var vector = new float[Dimensions];
            foreach (var token in SearchTextNormalizer.Tokenize(t))
                vector[(int)((uint)StableHash(token) % (uint)Dimensions)] += 1;
            var norm = MathF.Sqrt(vector.Sum(v => v * v));
            if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
            return (ReadOnlyMemory<float>)vector;
        }).ToList();
        return Task.FromResult(vectors);
    }

    private static int StableHash(string value)
    {
        unchecked
        {
            var hash = (int)2166136261;
            foreach (var ch in value) hash = (hash ^ ch) * 16777619;
            return hash;
        }
    }
}

internal static class TestOptions
{
    public static IOptions<AizenAiOptions> Create(Action<AizenAiOptions>? configure = null)
    {
        var options = new AizenAiOptions();
        configure?.Invoke(options);
        return Options.Create(options);
    }
}
