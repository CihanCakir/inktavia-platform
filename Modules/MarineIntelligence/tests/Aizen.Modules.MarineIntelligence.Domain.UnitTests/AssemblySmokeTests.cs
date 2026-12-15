namespace Aizen.Modules.MarineIntelligence.Domain.UnitTests;

public sealed class AssemblySmokeTests
{
    [Fact]
    public void Assembly_HasExpectedName()
    {
        var assembly = typeof(Aizen.Modules.MarineIntelligence.Domain.DomainAssemblyMarker).Assembly;

        Assert.Equal("Aizen.Modules.MarineIntelligence.Domain", assembly.GetName().Name);
    }
}
