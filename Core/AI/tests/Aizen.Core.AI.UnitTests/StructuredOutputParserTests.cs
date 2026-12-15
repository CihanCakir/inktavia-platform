using System.ComponentModel.DataAnnotations;
using Aizen.Core.AI.Output;
using FluentAssertions;

namespace Aizen.Core.AI.UnitTests;

public sealed class StructuredOutputParserTests
{
    public enum Urgency { Routine, Soon, Immediate }

    public sealed class ServiceNeedAssessment
    {
        [Required, StringLength(64, MinimumLength = 2)]
        public required string Category { get; init; }

        [Range(0.0, 1.0)]
        public double Confidence { get; init; }

        public Urgency Urgency { get; init; }

        public required string[] SourceMarkers { get; init; }
    }

    [Fact]
    public void Parses_a_valid_answer()
    {
        var result = StructuredOutputParser.Parse<ServiceNeedAssessment>(
            """{"category":"engine-cooling","confidence":0.8,"urgency":"Soon","sourceMarkers":["S1"]}""");

        result.IsValid.Should().BeTrue();
        result.Value!.Urgency.Should().Be(Urgency.Soon);
        result.Value.SourceMarkers.Should().Equal("S1");
    }

    [Fact]
    public void Accepts_a_fenced_answer()
        => StructuredOutputParser.Parse<ServiceNeedAssessment>(
                "```json\n{\"category\":\"hull\",\"confidence\":0.5,\"urgency\":\"Routine\",\"sourceMarkers\":[]}\n```")
            .IsValid.Should().BeTrue();

    [Theory]
    [InlineData("""{"category":"hull","confidence":0.5,"urgency":"Routine","sourceMarkers":[],"toolCall":"PublishRequest"}""")]
    [InlineData("""{"confidence":0.5,"urgency":"Routine","sourceMarkers":[]}""")]
    [InlineData("""{"category":"hull","confidence":1.5,"urgency":"Routine","sourceMarkers":[]}""")]
    [InlineData("""{"category":"h","confidence":0.5,"urgency":"Routine","sourceMarkers":[]}""")]
    [InlineData("""{"category":"hull","confidence":0.5,"urgency":2,"sourceMarkers":[]}""")]
    [InlineData("I think the engine is overheating.")]
    [InlineData("null")]
    [InlineData("   ")]
    public void Rejects_anything_that_does_not_match_the_schema(string raw)
    {
        var result = StructuredOutputParser.Parse<ServiceNeedAssessment>(raw);

        result.IsValid.Should().BeFalse();
        result.Value.Should().BeNull();
        result.Errors.Should().NotBeEmpty();
    }
}
