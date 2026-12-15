using FluentValidation;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Approval.RejectProposal;

public sealed class RejectProposalCommandValidator : AbstractValidator<RejectProposalCommand>
{
    public RejectProposalCommandValidator()
    {
        RuleFor(x => x.OwnerUserId).GreaterThan(0);
        RuleFor(x => x.RunId).GreaterThan(0);
    }
}
