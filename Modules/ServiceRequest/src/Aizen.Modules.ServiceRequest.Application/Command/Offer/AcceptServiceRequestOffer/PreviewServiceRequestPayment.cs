using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.Payment.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.Response.Offer;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;

namespace Aizen.Modules.ServiceRequest.Application.Command.Offer;

public sealed class PreviewServiceRequestPayment(long serviceRequestId, long offerId)
    : AizenQuery<ServiceRequestPaymentPreviewResponse>
{
    public long ServiceRequestId { get; } = serviceRequestId;
    public long OfferId { get; } = offerId;
}

/// <summary>Uses the same offer, frozen FX and fee calculation as checkout. Never calls the checkout endpoint.</summary>
public sealed class PreviewServiceRequestPaymentHandler(
    IServiceRequestRepository requests, IServiceRequestOfferRepository offers, IAizenInfoAccessor info,
    IPaymentModuleRemoteCall payment, Services.Pricing.PricingAttributeSnapshotResolver pricing,
    Services.Travel.TravelPricingSnapshotResolver travel)
    : AizenQueryHandler<PreviewServiceRequestPayment, ServiceRequestPaymentPreviewResponse>
{
    public override async Task<ServiceRequestPaymentPreviewResponse?> Handle(PreviewServiceRequestPayment request, CancellationToken ct)
    {
        var user = info.UserInfoAccessor.UserInfo;
        var sr = await requests.GetByIdAsync(request.ServiceRequestId, ct)
            ?? throw new AizenBusinessException("Service request not found.");
        var offer = await offers.GetByIdAsync(request.OfferId, ct)
            ?? throw new AizenBusinessException("Offer not found.");
        AcceptServiceRequestOfferCommandHandler.RequirePayable(sr, offer, user.UserId);
        var input = AcceptServiceRequestOfferCommandHandler.BuildEconomicsRequest(sr, offer,
            await pricing.ResolveForOfferAsync(offer, ct), await travel.ResolveForOfferAsync(offer, ct));
        var result = await payment.PreviewServiceRequestEconomicsAsync(input, $"Bearer {user.AccessToken}", ct);
        if (!result.CanProceed || !result.ProviderSplitEligible || result.CustomerTotalAmount <= 0m ||
            result.PlatformFeeNet + result.PlatformFeeVat != result.PlatformFeeGross)
            throw new AizenBusinessException("Offer is not payable.");
        return new ServiceRequestPaymentPreviewResponse(result.CustomerTotalAmount - result.PlatformFeeGross,
            result.PlatformFeeNet, result.PlatformFeeVat, result.CustomerTotalAmount, input.CurrencyCode);
    }
}
