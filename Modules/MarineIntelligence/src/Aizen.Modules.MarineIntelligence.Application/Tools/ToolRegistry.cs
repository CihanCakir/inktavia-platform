using System.ComponentModel;
using System.Reflection;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>
/// The allow-list: which of the <see cref="IAgentTool"/> implementations registered in DI are actually callable
/// by the MODEL, per <c>MarineIntelligence:Tools:Enabled</c> (defaults to just <c>get_vessel_context</c> when
/// unset). The model only ever sees <see cref="GetDeclarations"/>'s output — name, description, JSON schema —
/// never a live delegate; execution always goes through <c>ToolGateway.InvokeAsync</c>, which asks this
/// registry whether a requested tool name is enabled before doing anything else.
///
/// Decision 4 (mi/05) is a two-layer defence: <see cref="GetDeclarations"/> hard-excludes every tool above
/// <see cref="AgentActionLevel.Prepare"/> REGARDLESS of configuration — the model can never be shown
/// <c>create_service_request</c>, full stop. <see cref="TryGetEnabledTool"/> stays config-driven and
/// level-unaware on purpose: if a tool above <c>Prepare</c> were ever (mis)configured into
/// <c>MarineIntelligence:Tools:Enabled</c>, the model could still try to request it by name (it already knows
/// every tool's name from training or guessing), and <c>ToolGateway.InvokeAsync</c>'s own level check is the
/// backstop that rejects and audits that attempt (decision 10) — a backstop that only exists if this lookup can
/// still find the tool. The approved-only lookup (<see cref="TryGetApprovedTool"/>) is a third, independent
/// path, used only by <c>ToolGateway.InvokeApprovedAsync</c>, which a model-requested call can never reach.
/// </summary>
public sealed class ToolRegistry
{
    private static readonly string[] DefaultEnabledToolNames = { "get_vessel_context" };

    private readonly IReadOnlyDictionary<string, IAgentTool> _enabledTools;
    private readonly IReadOnlyDictionary<string, IAgentTool> _approvedOnlyTools;

    public ToolRegistry(IEnumerable<IAgentTool> tools, IConfiguration configuration)
    {
        var byName = tools.ToDictionary(t => t.Name, StringComparer.Ordinal);

        var configuredNames = configuration.GetSection("MarineIntelligence:Tools:Enabled").Get<string[]>();
        var enabledNames = configuredNames is { Length: > 0 } ? configuredNames : DefaultEnabledToolNames;

        _enabledTools = enabledNames
            .Where(byName.ContainsKey)
            .ToDictionary(name => name, name => byName[name], StringComparer.Ordinal);

        _approvedOnlyTools = byName.Values
            .Where(tool => tool.Level == AgentActionLevel.ExecuteLow)
            .ToDictionary(tool => tool.Name, tool => tool, StringComparer.Ordinal);
    }

    /// <summary>Config-driven, level-unaware lookup — see the class remarks for why this must NOT also hard-
    /// filter by level: <c>ToolGateway.InvokeAsync</c>'s own level check needs to still find a misconfigured
    /// tool so it can reject and audit the attempt, instead of this lookup silently hiding it first.</summary>
    public bool TryGetEnabledTool(string name, out IAgentTool? tool) => _enabledTools.TryGetValue(name, out tool);

    /// <summary>Used only by <c>ToolGateway.InvokeApprovedAsync</c> — never reachable from a model-requested
    /// tool call. Only ever matches an <see cref="AgentActionLevel.ExecuteLow"/> tool (the one level mi/05
    /// allows through an approval grant); <c>Financial</c>/<c>ExecuteProtected</c> tools do not exist yet and
    /// this registry would refuse them even if they did.</summary>
    public bool TryGetApprovedTool(string name, out IAgentTool? tool) => _approvedOnlyTools.TryGetValue(name, out tool);

    /// <summary>Declarations (name, description, JSON schema) for enabled tools — what the model is shown. Hard
    /// -excludes every tool above <see cref="AgentActionLevel.Prepare"/>, regardless of configuration
    /// (decision 4) — this is what actually keeps <c>create_service_request</c> out of the model's hands.</summary>
    public IReadOnlyList<AIFunctionDeclaration> GetDeclarations()
    {
        return _enabledTools.Values
            .Where(tool => tool.Level <= AgentActionLevel.Prepare)
            .Select(tool =>
            {
                var description = tool.GetType().GetCustomAttribute<DescriptionAttribute>()?.Description ?? tool.Name;
                var schema = AIJsonUtilities.CreateJsonSchema(tool.ArgumentsType, description);
                return AIFunctionFactory.CreateDeclaration(tool.Name, description, schema);
            })
            .ToList();
    }
}
