using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.ServiceRequest;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.ServiceRequest;

public sealed class PreviewMobileOfferQuery(long serviceRequestId, long offerId) : AizenQuery<MobilePaymentPreviewDto>
{
    public long ServiceRequestId { get; } = serviceRequestId;
    public long OfferId { get; } = offerId;
}

public sealed class PreviewMobileOfferQueryHandler(
    IParticipantProfileResolver resolver, IParticipantIdentityHolder holder, IServiceRequestRemoteCall sr)
    : AizenQueryHandler<PreviewMobileOfferQuery, MobilePaymentPreviewDto>
{
    public override async Task<MobilePaymentPreviewDto?> Handle(PreviewMobileOfferQuery request,
        CancellationToken cancellationToken)
    {
        var resolution = await resolver.ResolveAsync(cancellationToken);
        if (resolution.ProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");

        await MobileServiceRequestMapper.EnsureOwnedAsync(
            sr, request.ServiceRequestId, holder.UserId ?? 0, cancellationToken);

        var quote = (await sr.PreviewOwnerOffer(request.ServiceRequestId, request.OfferId))?.Body;
        if (quote is null || quote.CurrencyCode != "TRY" || quote.CustomerTotalAmount <= 0 ||
            quote.ServiceAmount + quote.PlatformFeeNet + quote.PlatformFeeVat != quote.CustomerTotalAmount)
            throw new AizenBusinessException("Could not verify payment total.");

        return new MobilePaymentPreviewDto
        {
            ServiceAmount = quote.ServiceAmount,
            PlatformFeeNet = quote.PlatformFeeNet,
            PlatformFeeVat = quote.PlatformFeeVat,
            CustomerTotalAmount = quote.CustomerTotalAmount,
            CurrencyCode = quote.CurrencyCode,
        };
    }
}
