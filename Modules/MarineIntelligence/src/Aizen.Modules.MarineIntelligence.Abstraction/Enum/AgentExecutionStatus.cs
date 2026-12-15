namespace Aizen.Modules.MarineIntelligence.Abstraction.Enum;

/// <summary>State of a single step or tool invocation inside a run.</summary>
public enum AgentExecutionStatus
{
    Started = 1,
    Succeeded = 2,
    Failed = 3,
    /// <summary>Dropped without a result (cancelled run, or recovered after the owner disappeared).</summary>
    Abandoned = 4,
    OutcomeUnknown = 5,
}
