using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>
/// A single tool the agent loop (mi/04) may ask the <c>ToolGateway</c> to invoke. Implementations are plain DI
/// services discovered by <see cref="ToolRegistry"/> — the model never calls this interface directly; it only
/// ever sees <see cref="ToolRegistry"/>'s declarations, and every execution goes through
/// <c>ToolGateway.InvokeAsync</c>.
/// </summary>
public interface IAgentTool
{
    /// <summary>Stable tool name, e.g. "get_vessel_context". Used as the config/registry key.</summary>
    string Name { get; }

    /// <summary>Tool version, e.g. "1". Recorded on every <c>ToolInvocationEntity</c> for this tool.</summary>
    string Version { get; }

    AgentActionLevel Level { get; }

    /// <summary>The typed argument record this tool deserializes its arguments into.</summary>
    Type ArgumentsType { get; }

    TimeSpan Timeout { get; }

    Task<ToolOutcome> ExecuteAsync(ToolExecutionContext context, object arguments, CancellationToken ct);
}
