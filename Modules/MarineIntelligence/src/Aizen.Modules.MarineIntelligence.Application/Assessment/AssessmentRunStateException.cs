namespace Aizen.Modules.MarineIntelligence.Application.Assessment;

/// <summary>Thrown when a command needs the run (or its proposal) in a specific state and it is not — e.g.
/// answering clarification needs <c>AwaitingUserInput</c>, <c>approve</c> needs a matching <c>ProposalVersion</c>
/// (mi/05 decision 2, code <c>proposal-changed</c>), editing needs no locking grant (mi/05 decision 1, code
/// <c>proposal-locked</c>). The owner controller maps this to 409 with <see cref="Code"/> in the body.</summary>
public sealed class InvalidAssessmentRunStateException : InvalidOperationException
{
    public string Code { get; }

    public InvalidAssessmentRunStateException(string message, string code = "invalid-run-state") : base(message)
    {
        Code = code;
    }
}
