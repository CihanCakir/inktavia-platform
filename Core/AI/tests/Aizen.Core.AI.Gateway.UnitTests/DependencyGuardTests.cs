using FluentAssertions;

namespace Aizen.Core.AI.Gateway.UnitTests;

/// <summary>
/// Core/AI itself must stay free of vendor SDKs (core-ai/02): a module that does not register a provider package
/// must not pull Anthropic's or OllamaSharp's SDK in. Only the two provider packages may reference them.
/// </summary>
public sealed class DependencyGuardTests
{
    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Aizen.sln")))
        {
            var parent = Directory.GetParent(dir) ?? throw new InvalidOperationException("Aizen.sln not found above " + AppContext.BaseDirectory);
            dir = parent.FullName;
        }
        return dir;
    }

    [Theory]
    [InlineData("Core/AI/src/Aizen.Core.AI.Abstraction/Aizen.Core.AI.Abstraction.csproj")]
    [InlineData("Core/AI/src/Aizen.Core.AI/Aizen.Core.AI.csproj")]
    [InlineData("Core/AI/src/Aizen.Core.AI.Gateway/Aizen.Core.AI.Gateway.csproj")]
    [InlineData("Core/AI/src/Aizen.Core.AI.Postgres/Aizen.Core.AI.Postgres.csproj")]
    public void CoreAiProject_DoesNotReferenceAnthropicOrOllamaSharp(string relativePath)
    {
        var fullPath = Path.Combine(RepoRoot(), relativePath);
        var content = File.ReadAllText(fullPath);

        content.Should().NotContain("\"Anthropic\"", $"{relativePath} must not reference the Anthropic SDK");
        content.Should().NotContain("OllamaSharp", $"{relativePath} must not reference OllamaSharp");
    }

    [Theory]
    [InlineData("Core/AI/src/Aizen.Core.AI.Providers.Anthropic/Aizen.Core.AI.Providers.Anthropic.csproj", "\"Anthropic\"")]
    [InlineData("Core/AI/src/Aizen.Core.AI.Providers.Ollama/Aizen.Core.AI.Providers.Ollama.csproj", "OllamaSharp")]
    public void ProviderProject_DoesReferenceItsOwnSdk(string relativePath, string expectedReference)
    {
        var fullPath = Path.Combine(RepoRoot(), relativePath);
        var content = File.ReadAllText(fullPath);

        content.Should().Contain(expectedReference);
    }
}
