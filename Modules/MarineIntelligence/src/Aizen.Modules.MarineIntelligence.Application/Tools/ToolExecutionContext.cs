namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>
/// Scope a tool executes under: always the run's own owner and vessel, never anything read from the model's
/// arguments. <c>ToolGateway</c> builds this once per invocation from the loaded <c>AgentRunEntity</c>.
/// </summary>
public sealed record ToolExecutionContext(long RunId, long OwnerUserId, long VesselId, string CorrelationId);
