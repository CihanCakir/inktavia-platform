using System.Text;
using System.Text.RegularExpressions;
using Aizen.Core.AI.Abstraction.Knowledge;

namespace Aizen.Core.AI.Knowledge;

/// <summary>
/// Splits Markdown or plain text into chunks that follow the document's own structure: headings start a new
/// section and are kept as <see cref="TextChunk.HeadingPath"/>, paragraphs are packed up to
/// <see cref="ChunkingOptions.MaxChars"/>, long paragraphs are split at sentence ends, and consecutive chunks of
/// one section share <see cref="ChunkingOptions.OverlapChars"/> characters. Headings inside code fences are ignored.
/// </summary>
public sealed partial class MarkdownTextChunker : ITextChunker
{
    public const int MinMaxChars = 200;

    public IReadOnlyList<TextChunk> Split(string content, ChunkingOptions options)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        if (options.MaxChars < MinMaxChars) throw new ArgumentOutOfRangeException(nameof(options), "MaxChars is too small.");
        if (options.OverlapChars < 0 || options.OverlapChars > options.MaxChars / 2)
            throw new ArgumentOutOfRangeException(nameof(options), "OverlapChars must be between 0 and MaxChars / 2.");

        var chunks = new List<TextChunk>();
        foreach (var (headingPath, paragraphs) in ReadSections(content))
        {
            foreach (var text in Pack(paragraphs, options))
                chunks.Add(new TextChunk(chunks.Count, headingPath, text));
        }

        return chunks;
    }

    private static IEnumerable<(string HeadingPath, List<string> Paragraphs)> ReadSections(string content)
    {
        var headings = new List<(int Level, string Text)>();
        var paragraphs = new List<string>();
        var paragraph = new StringBuilder();
        var inFence = false;
        var lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();

            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                AppendLine(line);
                continue;
            }

            var heading = inFence ? null : HeadingPattern().Match(line);
            if (heading is { Success: true })
            {
                EndParagraph();
                if (paragraphs.Count > 0)
                {
                    yield return (Path(), paragraphs);
                    paragraphs = new List<string>();
                }

                var level = heading.Groups[1].Value.Length;
                headings.RemoveAll(h => h.Level >= level);
                headings.Add((level, heading.Groups[2].Value.Trim()));
                continue;
            }

            if (!inFence && line.Length == 0)
            {
                EndParagraph();
                continue;
            }

            AppendLine(line);
        }

        EndParagraph();
        if (paragraphs.Count > 0) yield return (Path(), paragraphs);

        void AppendLine(string line)
        {
            if (paragraph.Length > 0) paragraph.Append('\n');
            paragraph.Append(line);
        }

        void EndParagraph()
        {
            var text = paragraph.ToString().Trim();
            paragraph.Clear();
            if (text.Length > 0) paragraphs.Add(text);
        }

        string Path() => string.Join(" > ", headings.Select(h => h.Text));
    }

    private static IEnumerable<string> Pack(IEnumerable<string> paragraphs, ChunkingOptions options)
    {
        var current = new StringBuilder();
        foreach (var paragraph in paragraphs)
        {
            var pieces = paragraph.Length <= options.MaxChars
                ? new[] { paragraph }
                : Sentences(paragraph, options.MaxChars).ToArray();

            for (var i = 0; i < pieces.Length; i++)
            {
                // Paragraphs are joined with a blank line, sentences of one paragraph with a space.
                var joiner = i == 0 ? "\n\n" : " ";
                var separator = current.Length == 0 ? string.Empty : joiner;
                if (current.Length + separator.Length + pieces[i].Length <= options.MaxChars)
                {
                    current.Append(separator).Append(pieces[i]);
                    continue;
                }

                var finished = current.ToString();
                yield return finished;

                current.Clear();
                var overlap = Tail(finished, options.OverlapChars);
                if (overlap.Length > 0 && overlap.Length + joiner.Length + pieces[i].Length <= options.MaxChars)
                    current.Append(overlap).Append(joiner);
                current.Append(pieces[i]);
            }
        }

        if (current.Length > 0) yield return current.ToString();
    }

    private static IEnumerable<string> Sentences(string paragraph, int maxChars)
        => SentenceBoundary().Split(paragraph)
            .Where(s => s.Length > 0)
            .SelectMany(s => s.Length <= maxChars ? new[] { s } : HardSplit(s, maxChars));

    private static IEnumerable<string> HardSplit(string text, int maxChars)
    {
        var start = 0;
        while (start < text.Length)
        {
            var length = Math.Min(maxChars, text.Length - start);
            if (start + length < text.Length)
            {
                var space = text.LastIndexOf(' ', start + length - 1, length);
                if (space > start) length = space - start;
            }

            yield return text.Substring(start, length).Trim();
            start += length;
            while (start < text.Length && text[start] == ' ') start++;
        }
    }

    private static string Tail(string text, int chars)
    {
        if (chars == 0) return string.Empty;
        if (text.Length <= chars) return text;
        var start = text.Length - chars;
        var space = text.IndexOf(' ', start);
        return (space >= 0 && space < text.Length - 1 ? text[(space + 1)..] : text[start..]).Trim();
    }

    [GeneratedRegex(@"^\s{0,3}(#{1,6})\s+(.+?)\s*#*\s*$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"(?<=[.!?…])\s+")]
    private static partial Regex SentenceBoundary();
}
