using Aizen.Core.Messagebus.Abstraction.Messages;
using Aizen.Modules.Payment.Abstraction;
using Aizen.Modules.Payment.Abstraction.Enum;
using Aizen.Modules.Payment.Abstraction.Message;
using Aizen.Modules.Payment.Application.Services;
using Aizen.Modules.Payment.Consumers.ServiceRequest;
using Aizen.Modules.Payment.Domain.Entities.Transaction;
using Aizen.Modules.Payment.Domain.Interface.Repository;
using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aizen.Modules.Payment.Domain.UnitTests.Consumers;

/// <summary>
/// payment-01 — ServiceRequestCompletedConsumer must only release escrow from a Captured transaction.
/// PaymentTransactionEntity.Release() itself only accepts Captured (state-machine diagram in
/// PaymentTransactionEntity.cs), so every other status is not in a releasable state and must be skipped before any
/// gateway/payout side effect, not discovered by Release() throwing after a payout marker was already persisted.
/// </summary>
public sealed class ServiceRequestCompletedConsumerStatusGuardTests
{
    private const long SrId = 777;

    private sealed class Harness
    {
        public IPaymentTransactionRepository Transactions { get; } = Substitute.For<IPaymentTransactionRepository>();
        public IPayoutRecordRepository Payouts { get; } = Substitute.For<IPayoutRecordRepository>();
        public ServiceRequestCompletedConsumer Consumer { get; }

        public Harness()
        {
            var services = new ServiceCollection();
            // Base AizenBaseMessageConsumer ctor resolves these three request clients — substitute them.
            services.AddSingleton(Substitute.For<IRequestClient<AizenPrepareMessage<ServiceRequestCompletedMessage>>>());
            services.AddSingleton(Substitute.For<IRequestClient<AizenCommitMessage<ServiceRequestCompletedMessage>>>());
            services.AddSingleton(Substitute.For<IRequestClient<AizenRollbackMessage<ServiceRequestCompletedMessage>>>());
            services.AddSingleton(Transactions);
            services.AddSingleton(Payouts);
            // Never actually invoked by the status-guard paths under test; a real instance only needs to exist in DI.
            services.AddSingleton<ILogger<PaymentGatewayResolver>>(NullLogger<PaymentGatewayResolver>.Instance);
            services.AddSingleton(sp => new PaymentGatewayResolver(sp, sp.GetRequiredService<ILogger<PaymentGatewayResolver>>()));
            services.AddSingleton(Substitute.For<Aizen.Core.Messagebus.Abstraction.Senders.IAizenMessagePublisher>());
            services.AddSingleton<ILogger<ServiceRequestCompletedConsumer>>(
                NullLogger<ServiceRequestCompletedConsumer>.Instance);

            Consumer = new ServiceRequestCompletedConsumer(services.BuildServiceProvider());
        }
    }

    private static PaymentTransactionEntity NewTx(long? recipientProfileId = 200) =>
        PaymentTransactionEntity.Create(
            transactionCode: "TXN-GUARD-1", transactionType: TransactionType.ServiceRequestEscrow,
            contextType: TransactionContextType.ServiceRequest, contextId: SrId, contextSubId: 1,
            payerProfileId: 100, recipientProfileId: recipientProfileId, grossAmount: 1000m,
            commissionAmount: 100m, commissionRateSnapshot: 0.1m, vatOnCommission: 20m, netPayoutAmount: 880m,
            discountAmount: 0m, currencyCode: "TRY", gatewayProvider: "manual",
            idempotencyKey: "SR-777-OFFER-1", escrowRequired: true);

    private static PaymentTransactionEntity Captured(long? recipientProfileId = 200)
    {
        var tx = NewTx(recipientProfileId);
        tx.Capture("gw-ref");
        return tx;
    }

    private static PaymentTransactionEntity Released()
    {
        var tx = Captured();
        tx.Release();
        return tx;
    }

    private static PaymentTransactionEntity Disputed()
    {
        var tx = Captured();
        tx.Dispute();
        return tx;
    }

    private static PaymentTransactionEntity Refunded()
    {
        var tx = Captured();
        var record = TransactionRefundRecord.Create(tx.Id, "REF-1", 1000m, "TRY", RefundType.Full, RefundReason.ServiceNotDelivered);
        record.MarkProcessed("gw-refund-ref");
        tx.ApplyRefund(record);
        return tx;
    }

    private static PaymentTransactionEntity PartiallyRefunded()
    {
        var tx = Captured();
        var record = TransactionRefundRecord.Create(tx.Id, "REF-2", 200m, "TRY", RefundType.Partial, RefundReason.ServiceNotDelivered);
        record.MarkProcessed("gw-refund-ref-2");
        tx.ApplyRefund(record);
        return tx;
    }

    private static PaymentTransactionEntity Cancelled()
    {
        var tx = NewTx();
        tx.Cancel(CancellationReason.PayerRequest);
        return tx;
    }

    private static PaymentTransactionEntity Failed()
    {
        var tx = NewTx();
        tx.MarkFailed();
        return tx;
    }

    private static PaymentTransactionEntity PendingIntent() => NewTx();

    private static ServiceRequestCompletedMessage Msg() => new()
    {
        ServiceRequestId = SrId, OfferId = 1, ProviderProfileId = 200, PayerProfileId = 100,
        CompletedAtUtc = DateTime.UtcNow, AdminNote = "test",
    };

    // ── Prepare gate ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Prepare_true_for_Captured()
    {
        var h = new Harness();
        h.Transactions.GetByContextAsync(TransactionContextType.ServiceRequest, SrId, Arg.Any<CancellationToken>())
            .Returns(Captured());

        (await h.Consumer.ExecutePrepareMessage(Msg(), CancellationToken.None)).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(NonReleasableFixtures))]
    public async Task Prepare_false_for_non_Captured_status(Func<PaymentTransactionEntity> fixture)
    {
        var h = new Harness();
        h.Transactions.GetByContextAsync(TransactionContextType.ServiceRequest, SrId, Arg.Any<CancellationToken>())
            .Returns(fixture());

        (await h.Consumer.ExecutePrepareMessage(Msg(), CancellationToken.None)).Should().BeFalse();
    }

    // ── Commit guard (defense in depth — re-checked independently of Prepare) ──

    [Fact]
    public async Task Commit_releases_platform_only_Captured_without_touching_payouts()
    {
        var h = new Harness();
        var tx = Captured(recipientProfileId: null); // platform-only branch: tx.Release() directly, no gateway/payout
        h.Transactions.GetByContextAsync(TransactionContextType.ServiceRequest, SrId, Arg.Any<CancellationToken>())
            .Returns(tx);

        await h.Consumer.ExecuteCommitMessage(Msg(), CancellationToken.None);

        tx.Status.Should().Be(PaymentTransactionStatus.Released);
        await h.Payouts.DidNotReceive().AddAsync(Arg.Any<Aizen.Modules.Payment.Domain.Entities.Payout.PayoutRecordEntity>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(NonReleasableFixtures))]
    public async Task Commit_does_not_release_or_touch_payouts_for_non_Captured_status(Func<PaymentTransactionEntity> fixture)
    {
        var h = new Harness();
        var tx = fixture();
        var statusBefore = tx.Status;
        h.Transactions.GetByContextAsync(TransactionContextType.ServiceRequest, SrId, Arg.Any<CancellationToken>())
            .Returns(tx);

        await h.Consumer.ExecuteCommitMessage(Msg(), CancellationToken.None);

        tx.Status.Should().Be(statusBefore); // untouched
        await h.Payouts.DidNotReceive().AddAsync(Arg.Any<Aizen.Modules.Payment.Domain.Entities.Payout.PayoutRecordEntity>(), Arg.Any<CancellationToken>());
        await h.Transactions.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    public static IEnumerable<object[]> NonReleasableFixtures()
    {
        yield return new object[] { (Func<PaymentTransactionEntity>)Released };
        yield return new object[] { (Func<PaymentTransactionEntity>)Disputed };
        yield return new object[] { (Func<PaymentTransactionEntity>)Refunded };
        yield return new object[] { (Func<PaymentTransactionEntity>)PartiallyRefunded };
        yield return new object[] { (Func<PaymentTransactionEntity>)Cancelled };
        yield return new object[] { (Func<PaymentTransactionEntity>)Failed };
        yield return new object[] { (Func<PaymentTransactionEntity>)PendingIntent };
    }
}
