using Aizen.Core.CQRS.Handler;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;

namespace Aizen.Modules.ServiceRequest.Application.Query.ServiceRequest.GetServiceRequestReleaseEligibility;

/// <summary>
/// Single DB query (<see cref="IServiceRequestRepository.GetReleaseEligibilityAsync"/>), read-only. Eligible
/// statuses are <c>Completed</c> and <c>Closed</c> — both reached only through an explicit SR-side completion or
/// payment-release transition, never by payment capture age alone (see <c>ServiceRequestEntity.MarkCompleted</c>
/// and <c>ServiceRequestEntity.ReleasePayment</c>). A missing id is reported as <c>Exists = false</c>, not eligible.
/// </summary>
public sealed class GetServiceRequestReleaseEligibilityQueryHandler
    : AizenQueryHandler<GetServiceRequestReleaseEligibilityQuery, GetServiceRequestReleaseEligibilityResponse>
{
    private static readonly ServiceRequestStatus[] EligibleStatuses =
    {
        ServiceRequestStatus.Completed,
        ServiceRequestStatus.Closed,
    };

    private readonly IServiceRequestRepository _repository;

    public GetServiceRequestReleaseEligibilityQueryHandler(IServiceRequestRepository repository)
    {
        _repository = repository;
    }

    public override async Task<GetServiceRequestReleaseEligibilityResponse?> Handle(
        GetServiceRequestReleaseEligibilityQuery request, CancellationToken ct)
    {
        var rows = await _repository.GetReleaseEligibilityAsync(request.ServiceRequestIds, ct);
        var byId = rows.ToDictionary(r => r.Id);

        var items = request.ServiceRequestIds.Select(id =>
        {
            if (!byId.TryGetValue(id, out var row))
                return new ServiceRequestReleaseEligibilityItem(id, Exists: false, Status: null, IsReleaseEligible: false, HasOpenDispute: false);

            var isEligible = EligibleStatuses.Contains(row.Status) && !row.HasOpenDispute;
            return new ServiceRequestReleaseEligibilityItem(id, Exists: true, row.Status, isEligible, row.HasOpenDispute);
        }).ToList();

        return new GetServiceRequestReleaseEligibilityResponse(items);
    }
}
