namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>
/// Coarse category for a <see cref="ToolOutcome"/>; <see cref="ToolOutcome.ResultCode"/> carries the specific
/// reason in every case (e.g. "ok", "not-found", "tool-not-allowed", "tool-timeout").
/// </summary>
public enum ToolOutcomeStatus
{
    /// <summary>The tool ran to completion. Covers both a populated result and an expected empty one
    /// (e.g. GetVesselContextTool's "not-found" — the gateway reached the tool and it answered).</summary>
    Success,

    /// <summary>The gateway refused to execute the tool at all (steps 2-5 of InvokeAsync): unknown/disabled tool,
    /// action-level policy, invalid arguments, or a vessel-scope mismatch.</summary>
    Rejected,

    /// <summary>The tool was invoked but did not complete: it timed out or threw.</summary>
    Error
}
