namespace Aizen.Modules.Trust.Application.UnitTests;

public sealed class AssemblySmokeTests
{
    [Fact]
    public void Assembly_HasExpectedName()
    {
        var assembly = typeof(Aizen.Modules.Trust.Application.ApplicationAssemblyMarker).Assembly;

        Assert.Equal("Aizen.Modules.Trust.Application", assembly.GetName().Name);
    }
}
