namespace Aizen.Core.AI.Abstraction.Knowledge;

/// <summary>One piece of a document produced by an <see cref="ITextChunker"/>.</summary>
/// <param name="Ordinal">0-based position inside the document.</param>
/// <param name="HeadingPath">Markdown headings above the piece, joined with " > "; empty when there are none.</param>
public sealed record TextChunk(int Ordinal, string HeadingPath, string Text);

public sealed class ChunkingOptions
{
    /// <summary>Upper bound of a chunk in characters (roughly 300 tokens at the default).</summary>
    public int MaxChars { get; set; } = 1200;

    /// <summary>Characters repeated from the end of the previous chunk when a section is split.</summary>
    public int OverlapChars { get; set; } = 150;
}

public interface ITextChunker
{
    IReadOnlyList<TextChunk> Split(string content, ChunkingOptions options);
}
