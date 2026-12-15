namespace Aizen.Modules.MarineIntelligence.Abstraction.Enum;

/// <summary>
/// Same five values, in the same order, as ServiceRequest's own priority enum — deliberately, so mi/05 can map
/// one to the other by ordinal/name when it turns an approved proposal into a real service request. MI never
/// references ServiceRequest.Abstraction directly for this; it keeps its own copy.
/// </summary>
public enum AssessmentPriority
{
    Low = 1,
    Normal = 2,
    High = 3,
    Urgent = 4,
    Emergency = 5
}
