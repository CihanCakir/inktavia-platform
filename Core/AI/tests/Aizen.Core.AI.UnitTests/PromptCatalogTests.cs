using Aizen.Core.AI.Abstraction.Prompts;
using Aizen.Core.AI.Prompts;
using FluentAssertions;

namespace Aizen.Core.AI.UnitTests;

public sealed class PromptCatalogTests
{
    private static readonly InMemoryPromptCatalog Catalog = new(new[]
    {
        new PromptTemplate("mi.intake", 1, "Tekne: {{vessel}}. Sorun: {{problem}}"),
        new PromptTemplate("mi.intake", 2, "Vessel: {{ vessel }}\nIssue: {{problem}}\nLanguage: {{language}}"),
    });

    [Fact]
    public void Renders_the_latest_version_by_default()
    {
        var rendered = Catalog.Render("mi.intake", new Dictionary<string, string>
        {
            ["vessel"] = "Bavaria 46", ["problem"] = "Motor ısınıyor", ["language"] = "tr",
        });

        rendered.Should().Be(new RenderedPrompt("mi.intake", 2, "Vessel: Bavaria 46\nIssue: Motor ısınıyor\nLanguage: tr"));
    }

    [Fact]
    public void Renders_a_pinned_version()
        => Catalog.Render("mi.intake", new Dictionary<string, string> { ["vessel"] = "X", ["problem"] = "Y" }, version: 1)
            .Text.Should().Be("Tekne: X. Sorun: Y");

    [Fact]
    public void Values_are_not_substituted_twice()
        => Catalog.Render("mi.intake", new Dictionary<string, string> { ["vessel"] = "{{problem}}", ["problem"] = "P" }, 1)
            .Text.Should().Be("Tekne: {{problem}}. Sorun: P");

    [Theory]
    [InlineData("vessel")]
    [InlineData("vessel", "problem", "extra")]
    public void Missing_or_unused_values_fail(params string[] keys)
    {
        var act = () => Catalog.Render("mi.intake", keys.ToDictionary(k => k, k => "v"), 1);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Unknown_prompt_or_version_fails()
    {
        ((Action)(() => Catalog.GetLatest("nope"))).Should().Throw<KeyNotFoundException>();
        ((Action)(() => Catalog.Get("mi.intake", 9))).Should().Throw<KeyNotFoundException>();
    }

    [Theory]
    [InlineData("MI.Intake", 1)]
    [InlineData("mi.intake", 0)]
    public void Invalid_registrations_fail(string id, int version)
    {
        var act = () => new InMemoryPromptCatalog(new[] { new PromptTemplate(id, version, "x") });
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Duplicate_versions_fail()
    {
        var act = () => new InMemoryPromptCatalog(new[] { new PromptTemplate("a", 1, "x"), new PromptTemplate("a", 1, "y") });
        act.Should().Throw<ArgumentException>();
    }
}
