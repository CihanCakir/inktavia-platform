using FluentValidation;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal;

public sealed class ApproveProposalCommandValidator : AbstractValidator<ApproveProposalCommand>
{
    public ApproveProposalCommandValidator()
    {
        RuleFor(x => x.OwnerUserId).GreaterThan(0);
        RuleFor(x => x.RunId).GreaterThan(0);
        RuleFor(x => x.ProposalVersion).GreaterThan(0);
    }
}
