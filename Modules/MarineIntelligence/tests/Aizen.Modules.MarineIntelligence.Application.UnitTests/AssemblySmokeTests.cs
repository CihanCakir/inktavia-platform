namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

public sealed class AssemblySmokeTests
{
    [Fact]
    public void Assembly_HasExpectedName()
    {
        var assembly = typeof(Aizen.Modules.MarineIntelligence.Application.ApplicationAssemblyMarker).Assembly;

        Assert.Equal("Aizen.Modules.MarineIntelligence.Application", assembly.GetName().Name);
    }
}
