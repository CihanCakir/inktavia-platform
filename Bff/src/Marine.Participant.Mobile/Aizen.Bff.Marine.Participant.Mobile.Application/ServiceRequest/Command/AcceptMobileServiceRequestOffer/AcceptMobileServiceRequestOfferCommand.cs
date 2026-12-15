using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.ServiceRequest;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.ServiceRequest;

/// <summary>POST /api/v1/mobile/service-requests/{id}/offers/{offerId}/accept — the owner accepts a received offer.
/// The module runs BE-P8 economics + escrow (capture-at-accept) before committing; on Rejected/ConfigError it
/// throws (no half-accept). Returns the accepted offer's SR + the payment status read straight after accept.
/// Amounts/provider ids are server-owned — customer consent must match the server calculation.</summary>
public sealed class AcceptMobileServiceRequestOfferCommand : AizenCommand<MobileAcceptOfferResultDto>
{
    public AcceptMobileServiceRequestOfferCommand(long serviceRequestId, long offerId, MobilePaymentConsent? consent)
    {
        if (consent is null || consent.CurrencyCode != "TRY" || consent.ExpectedTotal <= 0
            || decimal.Round(consent.ExpectedTotal, 2) != consent.ExpectedTotal)
            throw new AizenBusinessException("A confirmed TRY total is required.");
        ExpectedTotal = consent.ExpectedTotal;
        CurrencyCode = consent.CurrencyCode;
        ServiceRequestId = serviceRequestId;
        OfferId = offerId;
    }

    public long ServiceRequestId { get; }
    public decimal ExpectedTotal { get; }
    public string CurrencyCode { get; }
    public long OfferId { get; }
}
