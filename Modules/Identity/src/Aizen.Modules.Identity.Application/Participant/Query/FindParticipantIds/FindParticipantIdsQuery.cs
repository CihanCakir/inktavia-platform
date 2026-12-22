using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Modules.Identity.Abstraction.Dto.Participant;
using Aizen.Modules.Identity.Domain.Interface;

namespace Aizen.Modules.InktaviaStore.Application.Identity.Query.Participant;

public sealed class FindParticipantIdsQuery(string subject) : AizenQuery<ParticipantProfileIdDto>
{
    public string Subject { get; } = subject;
}

public sealed class FindParticipantIdsQueryHandler(IUserProfileRepository profiles)
    : AizenQueryHandler<FindParticipantIdsQuery, ParticipantProfileIdDto>
{
    public override async Task<ParticipantProfileIdDto> Handle(FindParticipantIdsQuery request, CancellationToken cancellationToken)
        => await profiles.FindParticipantIdsAsync(request.Subject, cancellationToken)
            ?? new ParticipantProfileIdDto();
}
