using Aizen.Modules.Notification.Application.Services;

namespace Aizen.Modules.Notification.Application.UnitTests;

public sealed class SinglePassTemplateTests
{
    [Fact]
    public void RepeatedMissingKeysAreReportedInOrderWithoutReturningPartialText()
    {
        var vars = new Dictionary<string, string> { ["title"] = "Hello" };
        var actual = new TemplateInterpolator().TryInterpolateStrict(
            "{{absent}} {{title}} {{next}} {{absent}}", vars, out var missing);
        Assert.Null(actual);
        Assert.Equal(new[] { "absent", "next" }, missing);
    }

    [Fact]
    public void ReplacementsStayLiteralAndUseTheDictionaryComparer()
    {
        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["name"] = "$1{{new}}" };
        var actual = new TemplateInterpolator().TryInterpolateStrict(
            "{{Name}} & {{name}}", vars, out var missing);
        Assert.Equal("$1{{new}} & $1{{new}}", actual);
        Assert.Empty(missing);
    }
}
