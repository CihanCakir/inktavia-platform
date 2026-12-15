using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;

/// <summary>Description of a tool invocation that is about to start.</summary>
/// <param name="ToolName">Registered tool name.</param>
/// <param name="ToolVersion">Registered tool version.</param>
/// <param name="ActionLevel">How much the tool can change.</param>
/// <param name="ArgumentsHash">Hash of the canonical arguments; raw arguments are not stored on the run.</param>
/// <param name="IdempotencyKey">Required for side-effecting calls so the result can be reconciled later.</param>
public sealed record AgentToolCall(
    string ToolName,
    string ToolVersion,
    AgentActionLevel ActionLevel,
    string ArgumentsHash,
    string? IdempotencyKey = null);
