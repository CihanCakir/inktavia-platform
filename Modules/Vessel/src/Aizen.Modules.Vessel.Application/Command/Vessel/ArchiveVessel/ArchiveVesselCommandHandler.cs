using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.Vessel.Domain.Interface.Repository;
using Aizen.Modules.Vessel.Domain.Interface.Service;
using Aizen.Modules.Vessel.Abstraction.Response.Vessel;

namespace Aizen.Modules.Vessel.Application.Command.Vessel;

[DocumentationInfo("Archive Vessel Command Handler", "Archives a vessel and invalidates vessel and list caches.")]
public sealed class ArchiveVesselCommandHandler : AizenCommandHandler<ArchiveVesselCommand, ArchiveVesselResponse>
{
    private readonly IVesselRepository _vesselRepository;
    private readonly IVesselCacheInvalidationService _invalidation;
    private readonly IVesselAccessService _accessService;
    private readonly IAizenInfoAccessor _info;

    private readonly ILogger<ArchiveVesselCommandHandler>? _logger;

    public ArchiveVesselCommandHandler(
        IVesselRepository vesselRepository,
        IVesselCacheInvalidationService invalidation,
        IVesselAccessService accessService,
        IAizenInfoAccessor info,
        ILogger<ArchiveVesselCommandHandler>? logger = null)
    {
        _vesselRepository = vesselRepository;
        _invalidation = invalidation;
        _accessService = accessService;
        _info = info;
        _logger = logger;
    }

    public override async Task<ArchiveVesselResponse?> Handle(ArchiveVesselCommand request, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var currentUserId = _info.UserInfoAccessor.UserInfo.UserId;
        await _accessService.EnsureCanEditAsync(request.VesselId, currentUserId, cancellationToken);

        var access = clock.Elapsed;
        var vessel = await _vesselRepository.GetByIdAsync(request.VesselId, cancellationToken)
            ?? throw new KeyNotFoundException($"Vessel {request.VesselId} not found.");

        var read = clock.Elapsed;
        if (vessel.IsArchived)
            throw new InvalidOperationException("Vessel is already archived.");

        // GetByIdAsync tracks the vessel. Update would also mark unrelated columns as modified.
        vessel.Archive(request.Request.Reason);
        var archived = clock.Elapsed;

        await _invalidation.InvalidateVesselAsync(vessel.Id, cancellationToken);
        var detail = clock.Elapsed;
        await _invalidation.InvalidateUserVesselListAsync(currentUserId, cancellationToken);

        var elapsed = clock.Elapsed;
        if (elapsed.TotalMilliseconds >= 250)
        {
            _logger?.LogInformation(
                "Slow Vessel Archive accessMs={AccessMs} readMs={ReadMs} detailEvictionMs={DetailEvictionMs} listEvictionMs={ListEvictionMs} handlerMs={HandlerMs}",
                access.TotalMilliseconds, (read - access).TotalMilliseconds, (detail - archived).TotalMilliseconds,
                (elapsed - detail).TotalMilliseconds, elapsed.TotalMilliseconds);
        }

        return new ArchiveVesselResponse(vessel.Id, vessel.IsArchived, vessel.ArchivedAt, vessel.ArchiveReason);
    }
}
