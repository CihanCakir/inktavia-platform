using Aizen.Modules.Payment.Abstraction;
using Aizen.Modules.Payment.Application.Gateway.Iyzico;
using Microsoft.Extensions.Options;
using Aizen.Modules.Payment.Abstraction.Model;
using Aizen.Modules.Payment.Application.Services;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.Payment.Abstraction.Enum;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Requests;
using Aizen.Modules.Payment.Application.Commands.CalculateServiceRequestEconomics;
using Aizen.Modules.Payment.Domain.Entities.Transaction;
using Aizen.Modules.Payment.Domain.Interface.Repository;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aizen.Modules.Payment.Domain.UnitTests.Economics;

public sealed class OfferPaymentConsentTests
{
    private static CalculateServiceRequestEconomicsRemoteCallRequest Request(
        decimal? amount, string? currency = "TRY", string key = "SR-510-OFFER-19") => new()
    {
        ServiceRequestId = 510, OfferId = 19, CurrencyCode = "TRY", IdempotencyKey = key,
        ProviderProfileId = 27, CustomerProfileId = 10, Lines = [],
        ExpectedTotal = amount, ExpectedCurrencyCode = currency
    };

    [Fact]
    public void HostedFormIsNeverACapture()
    {
        var hosted = new IyzicoMarketplacePaymentGatewayProvider(null!, Options.Create(new IyzicoConfiguration()),
            NullLogger<IyzicoMarketplacePaymentGatewayProvider>.Instance);
        Assert.Throws<AizenBusinessException>(() => OfferPaymentConsent.RequireSynchronousCheckout(hosted));
        Assert.Throws<AizenBusinessException>(() => OfferPaymentConsent.RequireCapture(
            new CheckoutInitResult { GatewayReference = "form", IsSuccess = true, CapturedAtInit = false }));
        Assert.Throws<AizenBusinessException>(() => OfferPaymentConsent.RequireCapture(
            new CheckoutInitResult { GatewayReference = "form", IsSuccess = true, CapturedAtInit = true, RedirectUrl = "hosted" }));
        OfferPaymentConsent.RequireSynchronousCheckout(new ManualPaymentGatewayProvider(
            NullLogger<ManualPaymentGatewayProvider>.Instance));
        OfferPaymentConsent.RequireCapture(
            new CheckoutInitResult { GatewayReference = "manual", IsSuccess = true, CapturedAtInit = true });
    }

    [Fact]
    public void RequiresExactConfirmationBeforeCharging()
    {
        OfferPaymentConsent.RequireMatch(Request(1318.80m), 1318.8m, "TRY");
        foreach (var bad in new[] { Request(null), Request(1200m), Request(1318.79m), Request(1318.81m),
                   Request(1318.80m, null), Request(1318.80m, "USD") })
            Assert.Throws<AizenBusinessException>(() => OfferPaymentConsent.RequireMatch(bad, 1318.8m, "TRY"));
    }

    [Fact]
    public void ChangeOrderCannotBypassOfferConfirmation()
    {
        var change = Request(null, key: "SR-510-OFFER-19-CO-2");
        OfferPaymentConsent.ValidateContext(change, true);
        Assert.Throws<AizenBusinessException>(() => OfferPaymentConsent.ValidateContext(change, false));
        Assert.Throws<AizenBusinessException>(() => OfferPaymentConsent.ValidateContext(Request(null), true));
    }

    [Fact]
    public async Task ReplayCannotAcceptADifferentPriceOrCreateAnotherCharge()
    {
        var tx = PaymentTransactionEntity.Create("QA-23", TransactionType.ServiceRequestEscrow,
            TransactionContextType.ServiceRequest, 510, 19, 10, 27, 1318.80m, 150m, .15m, 0m, 850m, 0m, "TRY",
            "manual", "SR-510-OFFER-19", true);
        tx.Capture("test");
        var repo = Substitute.For<IPaymentTransactionRepository>();
        repo.GetByIdempotencyKeyAsync("SR-510-OFFER-19", Arg.Any<CancellationToken>()).Returns(tx);
        var handler = new CalculateServiceRequestEconomicsCommandHandler(null!, null!, repo, null!, null!,
            null!, null!, null!, null!, null!, null!, null!, NullLogger<CalculateServiceRequestEconomicsCommandHandler>.Instance);
        await Assert.ThrowsAsync<AizenBusinessException>(() =>
            handler.Handle(new() { Request = Request(1200m) }, default));
        var result = await handler.Handle(new() { Request = Request(1318.80m) }, default);
        Assert.Equal(1318.8m, result!.CustomerTotalAmount);
        Assert.All(repo.ReceivedCalls(), c => Assert.Equal("GetByIdempotencyKeyAsync", c.GetMethodInfo().Name));
    }
}
