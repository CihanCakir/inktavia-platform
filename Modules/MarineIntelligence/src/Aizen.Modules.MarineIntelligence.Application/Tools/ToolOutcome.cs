using System.Text.Json;

namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>Result of one tool invocation attempt. Never carries the raw arguments JSON.</summary>
public sealed record ToolOutcome(ToolOutcomeStatus Status, string ResultCode, JsonElement? Payload);
