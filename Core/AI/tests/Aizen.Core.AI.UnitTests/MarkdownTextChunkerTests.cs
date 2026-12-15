using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Knowledge;
using FluentAssertions;

namespace Aizen.Core.AI.UnitTests;

public sealed class MarkdownTextChunkerTests
{
    private readonly MarkdownTextChunker _chunker = new();

    [Fact]
    public void Keeps_the_heading_path_of_each_section()
    {
        var chunks = _chunker.Split("""
            # Engine
            Intro text.

            ## Oil change
            Drain the oil.

            ## Impeller
            Replace yearly.

            # Hull
            Antifouling.
            """, new ChunkingOptions());

        chunks.Select(c => (c.HeadingPath, c.Text)).Should().Equal(
            ("Engine", "Intro text."),
            ("Engine > Oil change", "Drain the oil."),
            ("Engine > Impeller", "Replace yearly."),
            ("Hull", "Antifouling."));
        chunks.Select(c => c.Ordinal).Should().Equal(0, 1, 2, 3);
    }

    [Fact]
    public void Ignores_headings_inside_code_fences()
    {
        var chunks = _chunker.Split("# Setup\n```bash\n# not a heading\necho hi\n```\n", new ChunkingOptions());

        chunks.Should().ContainSingle().Which.HeadingPath.Should().Be("Setup");
        chunks[0].Text.Should().Contain("# not a heading");
    }

    [Fact]
    public void Splits_long_sections_within_the_limit_and_overlaps_them()
    {
        var sentences = Enumerable.Range(1, 60).Select(i => $"Sentence number {i} explains a step of the service.");
        var options = new ChunkingOptions { MaxChars = 300, OverlapChars = 60 };

        var chunks = _chunker.Split(string.Join(" ", sentences), options);

        chunks.Should().HaveCountGreaterThan(5);
        chunks.Should().OnlyContain(c => c.Text.Length <= options.MaxChars);
        string.Join(" ", chunks.Select(c => c.Text)).Should().Contain("Sentence number 60");
        // Each chunk starts with text from the last OverlapChars characters of the previous one.
        foreach (var (first, second) in chunks.Zip(chunks.Skip(1)))
            first.Text[^options.OverlapChars..].Should().Contain(second.Text[..20]);
    }

    [Fact]
    public void Breaks_a_single_word_longer_than_the_limit()
    {
        var chunks = _chunker.Split(new string('x', 650), new ChunkingOptions { MaxChars = 200, OverlapChars = 0 });

        chunks.Should().HaveCount(4);
        chunks.Should().OnlyContain(c => c.Text.Length <= 200);
        string.Concat(chunks.Select(c => c.Text)).Should().HaveLength(650);
    }

    [Fact]
    public void Returns_nothing_for_blank_content()
        => _chunker.Split("\n\n   \n", new ChunkingOptions()).Should().BeEmpty();

    [Theory]
    [InlineData(100, 0)]
    [InlineData(400, 300)]
    [InlineData(400, -1)]
    public void Rejects_unusable_options(int maxChars, int overlap)
    {
        var act = () => _chunker.Split("text", new ChunkingOptions { MaxChars = maxChars, OverlapChars = overlap });
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
