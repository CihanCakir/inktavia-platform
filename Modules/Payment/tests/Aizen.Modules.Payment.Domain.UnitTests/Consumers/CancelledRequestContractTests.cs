using Aizen.Core.Messagebus.Abstraction.Messages;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Modules.Payment.Abstraction.Enum;
using Aizen.Modules.Payment.Application.Services;
using Aizen.Modules.Payment.Consumers.ServiceRequest;
using Aizen.Modules.Payment.Domain.Interface.Repository;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Aizen.Modules.Payment.Domain.UnitTests.Consumers;

public sealed class CancelledRequestContractTests
{
    [Fact]
    public async Task Unpaid_request_reaches_payment_guard_and_stops_before_refund()
    {
        // Use the actual publisher type. Matching only the exchange name hid a different message URN.
        var repository = Substitute.For<IPaymentTransactionRepository>();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMassTransit(x => x.UsingInMemory());
        services.AddSingleton(repository);
        services.AddSingleton(Substitute.For<IAizenMessagePublisher>());
        services.AddSingleton(Substitute.For<IPaymentEconomicsSnapshotRepository>());
        services.AddSingleton(Substitute.For<IRefundAllocationPolicyRepository>());
        services.AddSingleton(Substitute.For<IRefundAllocationRepository>());
        services.AddSingleton(Substitute.For<IProviderBalanceRepository>());
        services.AddSingleton(Substitute.For<IFinancialLedgerRepository>());
        services.AddScoped<FinancialLedgerPostingService>();
        services.AddScoped<RefundAllocationService>();
        services.AddScoped<PaymentGatewayResolver>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var consumer = new ServiceRequestCancelledConsumer(scope.ServiceProvider);
        var handler = Assert.IsAssignableFrom<IConsumer<AizenPrepareMessage<ServiceRequestCancelledMessage>>>(consumer);
        var context = Substitute.For<ConsumeContext<AizenPrepareMessage<ServiceRequestCancelledMessage>>>();
        context.Message.Returns(new AizenPrepareMessage<ServiceRequestCancelledMessage>
        {
            Id = "cancel-721",
            Message = new ServiceRequestCancelledMessage { ServiceRequestId = 721, RequestCode = "SR-721" }
        });
        await handler.Consume(context);
        await repository.Received(1).GetByContextAsync(TransactionContextType.ServiceRequest, 721, Arg.Any<CancellationToken>());
        await context.DidNotReceive().GetSendEndpoint(Arg.Any<Uri>());
    }
}
