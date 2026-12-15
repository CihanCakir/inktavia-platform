using Aizen.Modules.MarineIntelligence.Application.Tools;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

public sealed class CanonicalJsonHasherTests
{
    [Fact]
    public void ComputeHash_SameArguments_DifferentKeyOrder_SameHash()
    {
        var a = CanonicalJsonHasher.ComputeHash("{\"a\":1,\"b\":2}");
        var b = CanonicalJsonHasher.ComputeHash("{\"b\":2,\"a\":1}");

        a.Should().Be(b);
    }

    [Fact]
    public void ComputeHash_DifferentValues_DifferentHash()
    {
        var a = CanonicalJsonHasher.ComputeHash("{\"a\":1}");
        var b = CanonicalJsonHasher.ComputeHash("{\"a\":2}");

        a.Should().NotBe(b);
    }

    [Fact]
    public void ComputeHash_NestedObjects_SortedAtEveryLevel()
    {
        var a = CanonicalJsonHasher.ComputeHash("{\"outer\":{\"a\":1,\"b\":2},\"z\":1}");
        var b = CanonicalJsonHasher.ComputeHash("{\"z\":1,\"outer\":{\"b\":2,\"a\":1}}");

        a.Should().Be(b);
    }
}
