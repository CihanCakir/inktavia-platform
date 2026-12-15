namespace Aizen.Core.AI.Abstraction.Output;

/// <summary>
/// A model answer parsed into <typeparamref name="T"/>. When <see cref="IsValid"/> is false the value must not be
/// acted on (no tool call, no persistence); the caller retries once or falls back to the manual flow.
/// </summary>
public sealed record StructuredOutputResult<T>(T? Value, IReadOnlyList<string> Errors) where T : class
{
    public bool IsValid => Value is not null && Errors.Count == 0;
}
