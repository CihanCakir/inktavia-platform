namespace Aizen.Modules.MarineIntelligence.Abstraction.Enum;

/// <summary>Labeling lifecycle for a training/eval example. <c>Eval</c> and <c>Train</c> are mutually exclusive
/// and final — no transition between them (enforced by <c>AssessmentExampleEntity.SetLabelStatus</c>).</summary>
public enum AssessmentExampleLabelStatus
{
    Raw = 1,
    Reviewed = 2,
    Train = 3,
    Eval = 4,
    Withdrawn = 5
}
