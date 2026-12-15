using Aizen.Core.AI.Abstraction.Retrieval;
using Aizen.Core.AI.Retrieval;
using FluentAssertions;

namespace Aizen.Core.AI.UnitTests;

public sealed class GroundingTests
{
    private static RetrievalHit Hit(string marker, string title, string text) => new(
        marker, Guid.NewGuid(), Guid.NewGuid(), 3, $"key:{marker}", title, "Bölüm", text, null, "tr", 0.1, 0.8, 1, 1);

    [Fact]
    public void Formats_numbered_sources_and_neutralises_markup_in_titles()
    {
        var result = new RetrievalResult("q", new[] { Hit("S1", "Motor \"<b>\" el kitabı", "Yağ 10W-40.") }, true);

        var context = GroundingFormatter.Format(result);

        context.Text.Should().Contain("<source id=\"S1\" title=\"Motor '(b)' el kitabı — Bölüm\" version=\"3\">\nYağ 10W-40.\n</source>");
        context.Sources.Should().ContainSingle();
    }

    [Fact]
    public void Drops_sources_that_do_not_fit()
    {
        var hits = Enumerable.Range(1, 5).Select(i => Hit($"S{i}", "Başlık", new string('x', 400))).ToArray();

        var context = GroundingFormatter.Format(new RetrievalResult("q", hits, true), maxChars: 1000);

        context.Sources.Select(s => s.Marker).Should().Equal("S1", "S2");
        context.Text.Length.Should().BeLessThanOrEqualTo(1000);
    }

    [Fact]
    public void Citation_check_separates_known_and_fabricated_markers()
    {
        var context = GroundingFormatter.Format(new RetrievalResult("q", new[] { Hit("S1", "A", "a"), Hit("S2", "B", "b") }, true));

        var check = CitationValidator.Check("İmpeller değişir [S1]. Ayrıca [S2, S7] ve [not a marker].", context);

        check.CitedMarkers.Should().Equal("S1", "S2");
        check.UnknownMarkers.Should().Equal("S7");
        check.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("Kaynak bulunamadı.", false)]
    [InlineData("Cevap [S1].", true)]
    public void Answer_needs_at_least_one_known_citation(string answer, bool valid)
    {
        var context = GroundingFormatter.Format(new RetrievalResult("q", new[] { Hit("S1", "A", "a") }, true));
        CitationValidator.Check(answer, context).IsValid.Should().Be(valid);
    }
}
