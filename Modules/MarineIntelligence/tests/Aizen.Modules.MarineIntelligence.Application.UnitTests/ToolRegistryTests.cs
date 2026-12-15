using Aizen.Modules.MarineIntelligence.Application.Tools;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

public sealed class ToolRegistryTests
{
    private static IConfiguration ConfigWithEnabled(params string[] names)
    {
        var data = new Dictionary<string, string?>();
        for (var i = 0; i < names.Length; i++) data[$"MarineIntelligence:Tools:Enabled:{i}"] = names[i];
        return new ConfigurationBuilder().AddInMemoryCollection(data).Build();
    }

    [Fact]
    public void TryGetEnabledTool_DefaultsToGetVesselContext_WhenConfigUnset()
    {
        var configuration = new ConfigurationBuilder().Build();
        var tool = new FakeTool("get_vessel_context");
        var registry = new ToolRegistry(new[] { tool }, configuration);

        registry.TryGetEnabledTool("get_vessel_context", out var found).Should().BeTrue();
        found.Should().BeSameAs(tool);
    }

    [Fact]
    public void GetDeclarations_OnlyIncludesEnabledTools()
    {
        var enabled = new FakeTool("tool_a");
        var disabled = new FakeTool("tool_b");
        var registry = new ToolRegistry(new IAgentTool[] { enabled, disabled }, ConfigWithEnabled("tool_a"));

        var declarations = registry.GetDeclarations();

        declarations.Should().ContainSingle();
        declarations.Single().Name.Should().Be("tool_a");
    }

    [Fact]
    public void GetDeclarations_GetVesselContextArgsSchema_HasVesselIdRequired_NoExtraProps()
    {
        var tool = new FakeTool("get_vessel_context") { ArgumentsTypeOverride = typeof(GetVesselContextArgs) };
        var registry = new ToolRegistry(new[] { tool }, ConfigWithEnabled("get_vessel_context"));

        var schema = registry.GetDeclarations().Single().JsonSchema;

        var properties = schema.GetProperty("properties");
        properties.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(new[] { "vesselId" });
        var required = schema.GetProperty("required").EnumerateArray().Select(e => e.GetString());
        required.Should().BeEquivalentTo(new[] { "vesselId" });
    }

    private sealed class FakeTool : IAgentTool
    {
        public FakeTool(string name) => Name = name;
        public string Name { get; }
        public string Version => "1";
        public Aizen.Modules.MarineIntelligence.Abstraction.Enum.AgentActionLevel Level
            => Aizen.Modules.MarineIntelligence.Abstraction.Enum.AgentActionLevel.Read;
        public Type ArgumentsTypeOverride { get; init; } = typeof(object);
        public Type ArgumentsType => ArgumentsTypeOverride;
        public TimeSpan Timeout => TimeSpan.FromSeconds(5);
        public Task<ToolOutcome> ExecuteAsync(ToolExecutionContext context, object arguments, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
