using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using FluentAssertions;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

public sealed class AcceptLanguageHelperTests
{
    [Theory]
    [InlineData("tr", "tr")]
    [InlineData("tr-TR", "tr")]
    [InlineData("en-US,en;q=0.9", "en")]
    [InlineData("fr-FR,tr;q=0.8,en;q=0.5", "tr")]
    [InlineData("fr-FR,de-DE", null)]
    [InlineData(null, null)]
    [InlineData("", null)]
    public void ResolvePreferred_ReturnsTheFirstSupportedPrimaryTag(string? header, string? expected)
    {
        AcceptLanguageHelper.ResolvePreferred(header).Should().Be(expected);
    }
}
