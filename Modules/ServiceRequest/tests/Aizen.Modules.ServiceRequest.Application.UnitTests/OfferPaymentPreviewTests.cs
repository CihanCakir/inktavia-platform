using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.Payment.Abstraction.Enum;
using Aizen.Modules.Payment.Abstraction.RemoteCall;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Requests;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Responses;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Application.Command.Offer;
using Aizen.Modules.ServiceRequest.Domain.Entities.Offer;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using NSubstitute;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class OfferPaymentPreviewTests
{
    [Theory]
    [InlineData(100, 510, true)]
    [InlineData(101, 510, false)]
    [InlineData(100, 511, false)]
    public async Task PreviewIsOwnerScopedAndNeverCharges(long owner, long offerRequestId, bool allowed)
    {
        var sr = ServiceRequestEntity.Create("SR-TEST", 100, 5, "MECH", null, "Engine service", null,
            ServiceRequestPriority.Normal, null, null, "TR", "IST", null, null, null, null, null);
        sr.Id = 510;
        sr.Publish();
        var offer = ServiceRequestOfferEntity.Create(offerRequestId, 27, 7, 1200m, "TRY", null, null, null, null, null, null);
        offer.Id = 19;
        offer.Submit();
        var requests = Substitute.For<IServiceRequestRepository>();
        requests.GetByIdAsync(510, default).Returns(sr);
        var offers = Substitute.For<IServiceRequestOfferRepository>();
        offers.GetByIdAsync(19, default).Returns(offer);
        var info = Substitute.For<IAizenInfoAccessor>();
        var users = Substitute.For<IAizenUserInfoAccessor>();
        users.UserInfo.Returns(new AizenUserInfo { UserId = owner });
        info.UserInfoAccessor.Returns(users);
        var payment = Substitute.For<IPaymentModuleRemoteCall>();
        payment.PreviewServiceRequestEconomicsAsync(Arg.Any<CalculateServiceRequestEconomicsRemoteCallRequest>(),
            Arg.Any<string>(), default).Returns(new CalculateServiceRequestEconomicsRemoteCallResponse
            {
                Decision = ProfitProtectionDecisionState.Approved, CustomerTotalAmount = 1318.8m,
                PlatformFeeNet = 99m, PlatformFeeVat = 19.8m, PlatformFeeGross = 118.8m
            });
        var handler = new PreviewServiceRequestPaymentHandler(requests, offers, info, payment,
            new(null!, null!), new(null!, null!));
        if (!allowed)
        {
            await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(new(510, 19), default));
            Assert.Empty(payment.ReceivedCalls());
            return;
        }
        var result = await handler.Handle(new(510, 19), default);
        Assert.Equal(1200m, result!.ServiceAmount);
        Assert.Equal(1318.8m, result.CustomerTotalAmount);
        Assert.Equal("TRY", result.CurrencyCode);
        Assert.Equal(nameof(IPaymentModuleRemoteCall.PreviewServiceRequestEconomicsAsync),
            Assert.Single(payment.ReceivedCalls()).GetMethodInfo().Name);
        Assert.Null(sr.PaymentTransactionId);
        Assert.Equal(ServiceRequestOfferStatus.Submitted, offer.Status);
        var accept = new AcceptServiceRequestOfferCommandHandler(requests, offers, info, null!, payment,
            null!, null!, null!, null!, null!);
        await Assert.ThrowsAsync<AizenBusinessException>(() => accept.Handle(new(510, new() { OfferId = 19 }), default));
        Assert.Single(payment.ReceivedCalls());
    }
}
