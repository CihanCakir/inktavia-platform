using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.ServiceRequest;
using Aizen.Bff.Marine.Participant.Mobile.Application.ServiceRequest;
using Aizen.Core.Infrastructure.Exception;
using Xunit;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class PaymentConsentTests
{
    [Fact]
    public void KeepsConfirmedTotalForModuleCheck()
    {
        var consent = new MobilePaymentConsent { ExpectedTotal = 1318.80m, CurrencyCode = "TRY" };
        var command = new AcceptMobileServiceRequestOfferCommand(510, 19, consent);
        consent.ExpectedTotal = 1200;
        Assert.Equal(1318.80m, command.ExpectedTotal);
        Assert.Equal("TRY", command.CurrencyCode);
    }

    [Fact]
    public void RejectsMissingOrMalformedConsent()
    {
        Assert.Throws<AizenBusinessException>(() => new AcceptMobileServiceRequestOfferCommand(510, 19, null));
        foreach (var (amount, currency) in new[] { (0m,"TRY"), (-50m,"TRY"), (1.005m,"TRY"), (100m,"EUR") })
        {
            var consent = new MobilePaymentConsent { ExpectedTotal = amount, CurrencyCode = currency };
            Assert.Throws<AizenBusinessException>(() => new AcceptMobileServiceRequestOfferCommand(510, 19, consent));
        }
    }
}
