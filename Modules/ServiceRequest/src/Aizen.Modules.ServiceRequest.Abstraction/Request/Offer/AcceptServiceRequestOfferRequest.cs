
namespace Aizen.Modules.ServiceRequest.Abstraction.Request.Offer;

[DocumentationInfo("Accept offer request", "Owner accepts a provider offer.")]
public sealed class AcceptServiceRequestOfferRequest
{
    public decimal? ExpectedTotal { get; set; }
    public string? CurrencyCode { get; set; }
    public long OfferId { get; set; }
}
