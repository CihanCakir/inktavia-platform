namespace Aizen.Modules.MarineIntelligence.Abstraction.Enum;

/// <summary>How much a tool invocation can change. Ordered from least to most consequential.</summary>
public enum AgentActionLevel
{
    /// <summary>Reads data only.</summary>
    Read = 1,
    /// <summary>Prepares a proposal inside this module; creates nothing elsewhere.</summary>
    Prepare = 2,
    /// <summary>Changes another module's data; needs the user's approval for the specific action.</summary>
    ExecuteLow = 3,
    ExecuteProtected = 4,
    /// <summary>Moves money.</summary>
    Financial = 5,
}
