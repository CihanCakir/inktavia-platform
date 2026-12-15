namespace Aizen.Modules.Trust.Domain.UnitTests;

public sealed class AssemblySmokeTests
{
    [Fact]
    public void Assembly_HasExpectedName()
    {
        var assembly = typeof(Aizen.Modules.Trust.Domain.DomainAssemblyMarker).Assembly;

        Assert.Equal("Aizen.Modules.Trust.Domain", assembly.GetName().Name);
    }
}
