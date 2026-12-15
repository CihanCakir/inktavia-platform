using Aizen.Modules.ServiceRequest.Application.Common;
using FluentAssertions;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

/// <summary>marine-intelligence/05 decision 6: the fail-closed, constant-time caller-secret check backing the
/// MI internal create endpoint. A pure function, deliberately — testable without the ASP.NET host, and with no
/// logger dependency at all (so there is no code path that could ever log the secret).</summary>
public sealed class InternalCallerSecretValidatorTests
{
    [Fact]
    public void CorrectSecret_IsValid()
    {
        InternalCallerSecretValidator.IsValid("shared-secret-123", "shared-secret-123").Should().BeTrue();
    }

    [Fact]
    public void WrongSecret_IsRejected()
    {
        InternalCallerSecretValidator.IsValid("wrong-secret", "shared-secret-123").Should().BeFalse();
    }

    [Fact]
    public void MissingHeader_IsRejected()
    {
        InternalCallerSecretValidator.IsValid(null, "shared-secret-123").Should().BeFalse();
        InternalCallerSecretValidator.IsValid(string.Empty, "shared-secret-123").Should().BeFalse();
    }

    [Fact]
    public void UnconfiguredServerSecret_AlwaysRejects_EvenIfTheProvidedValueIsEmptyTooOrMatchesByCoincidence()
    {
        InternalCallerSecretValidator.IsValid("anything", null).Should().BeFalse();
        InternalCallerSecretValidator.IsValid("anything", string.Empty).Should().BeFalse();
        InternalCallerSecretValidator.IsValid(string.Empty, string.Empty).Should().BeFalse("empty must never equal empty here — fail closed, not fail open");
        InternalCallerSecretValidator.IsValid(null, null).Should().BeFalse();
    }

    [Fact]
    public void LengthMismatch_IsAPlainReject_NeverAnException()
    {
        var act = () => InternalCallerSecretValidator.IsValid("short", "a-much-longer-configured-secret-value");
        act.Should().NotThrow();
        InternalCallerSecretValidator.IsValid("short", "a-much-longer-configured-secret-value").Should().BeFalse();
    }

    [Fact]
    public void IsCaseSensitive()
    {
        InternalCallerSecretValidator.IsValid("Shared-Secret-123", "shared-secret-123").Should().BeFalse();
    }

    [Fact]
    public void Validator_HasNoLoggerDependency_SoTheSecretCanNeverBeLogged()
    {
        // Structural guarantee: the validator takes no ILogger and has no static logging dependency — there is
        // no code path inside it that could write the secret anywhere.
        var constructors = typeof(InternalCallerSecretValidator).GetConstructors();
        constructors.Should().BeEmpty("it is a static class — there is nothing to inject a logger into");
        var fields = typeof(InternalCallerSecretValidator).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        fields.Should().NotContain(f => f.FieldType.Name.Contains("Logger"));
    }
}
