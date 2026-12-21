using Aizen.Core.Infrastructure.Api;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Core.Scheduler.Abstraction;
using Aizen.Modules.Payment.Abstraction;
using Aizen.Modules.Payment.Abstraction.Enum;
using Aizen.Modules.Payment.Abstraction.Message;
using Aizen.Modules.Payment.Abstraction.RemoteCall;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Requests;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Responses;
using Aizen.Modules.Payment.Domain.Entities.Transaction;
using Aizen.Modules.Payment.Domain.Interface.Repository;
using Aizen.Modules.Payment.Jobs;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Aizen.Modules.Payment.Domain.UnitTests.Jobs;

/// <summary>
/// payment-01 — the auto-release safety-net job now confirms SR completion via
/// <see cref="IPaymentServiceRequestRemoteCall"/> before publishing <c>ServiceRequestCompletedMessage</c>, instead
/// of acting on capture age alone.
/// </summary>
public sealed class PaymentAutoReleaseEligibilityJobTests
{
    // GetCapturedOlderThanAsync only ever returns Captured rows (query filter), so every job candidate fixture
    // is Captured. Id is left at its default (0) — the job only reads tx.ContextId (the SR id) for the published
    // message and tx.Id/tx.CapturedAt for logging, neither of which this test's assertions depend on.
    private static PaymentTransactionEntity CapturedTx(long srId, long txId = 1)
    {
        var tx = PaymentTransactionEntity.Create(
            transactionCode: $"TXN-AUTOREL-{txId}", transactionType: TransactionType.ServiceRequestEscrow,
            contextType: TransactionContextType.ServiceRequest, contextId: srId, contextSubId: 1,
            payerProfileId: 100, recipientProfileId: 200, grossAmount: 1000m,
            commissionAmount: 100m, commissionRateSnapshot: 0.1m, vatOnCommission: 20m, netPayoutAmount: 880m,
            discountAmount: 0m, currencyCode: "TRY", gatewayProvider: "manual",
            idempotencyKey: $"SR-{srId}-OFFER-1", escrowRequired: true);
        tx.Capture("gw-ref");
        return tx;
    }

    private sealed class Harness
    {
        public IPaymentTransactionRepository TxRepo { get; } = Substitute.For<IPaymentTransactionRepository>();
        public IAizenMessagePublisher Publisher { get; } = Substitute.For<IAizenMessagePublisher>();
        public IPaymentServiceRequestRemoteCall RemoteCall { get; } = Substitute.For<IPaymentServiceRequestRemoteCall>();
        public PaymentAutoReleaseEligibilityJob Job { get; }

        public Harness()
        {
            var services = new ServiceCollection();
            services.AddSingleton(TxRepo);
            services.AddSingleton(Publisher);
            services.AddSingleton(RemoteCall);
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            services.AddSingleton<ILogger<PaymentAutoReleaseEligibilityJob>>(
                Substitute.For<ILogger<PaymentAutoReleaseEligibilityJob>>());

            Job = new PaymentAutoReleaseEligibilityJob(
                Substitute.For<IAizenSchedulerLogger>(), services.BuildServiceProvider());
        }

        public void SetCandidates(params PaymentTransactionEntity[] txs)
            => TxRepo.GetCapturedOlderThanAsync(
                    TransactionContextType.ServiceRequest, Arg.Any<TimeSpan>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(txs.ToList());

        public void SetEligibility(params ServiceRequestReleaseEligibilityRemoteCallItem[] items)
            => RemoteCall.GetReleaseEligibilityAsync(
                    Arg.Any<GetServiceRequestReleaseEligibilityRemoteCallRequest>(), Arg.Any<CancellationToken>())
                .Returns(new AizenApiResponse<GetServiceRequestReleaseEligibilityRemoteCallResponse>(
                    AizenResponseHeader.Success(),
                    new GetServiceRequestReleaseEligibilityRemoteCallResponse { Items = items }));
    }

    private static ServiceRequestReleaseEligibilityRemoteCallItem Eligible(long srId, int status = 41) =>
        new() { ServiceRequestId = srId, Exists = true, Status = (ServiceRequestStatus)status, IsReleaseEligible = true, HasOpenDispute = false };

    private static ServiceRequestReleaseEligibilityRemoteCallItem NotEligible(long srId, int status, bool hasOpenDispute = false) =>
        new() { ServiceRequestId = srId, Exists = true, Status = (ServiceRequestStatus)status, IsReleaseEligible = false, HasOpenDispute = hasOpenDispute };

    [Fact]
    public async Task Eligible_candidate_publishes_once_with_SR_confirmed_note()
    {
        var h = new Harness();
        h.SetCandidates(CapturedTx(srId: 1, txId: 10));
        h.SetEligibility(Eligible(1, status: 41));

        await h.Job.ExecuteAsync(CancellationToken.None);

        await h.Publisher.Received(1).PublishAsync(
            Arg.Is<ServiceRequestCompletedMessage>(m =>
                m.ServiceRequestId == 1 && m.AdminNote != null && m.AdminNote.Contains("ServiceRequest status 41 confirmed")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InProgress_candidate_is_not_published()
    {
        var h = new Harness();
        h.SetCandidates(CapturedTx(srId: 2, txId: 20));
        h.SetEligibility(NotEligible(2, status: 30)); // InProgress

        await h.Job.ExecuteAsync(CancellationToken.None);

        await h.Publisher.DidNotReceive().PublishAsync(Arg.Any<ServiceRequestCompletedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Missing_SR_candidate_is_not_published()
    {
        var h = new Harness();
        h.SetCandidates(CapturedTx(srId: 3, txId: 30));
        h.SetEligibility(); // empty Items → SR 3 not found

        await h.Job.ExecuteAsync(CancellationToken.None);

        await h.Publisher.DidNotReceive().PublishAsync(Arg.Any<ServiceRequestCompletedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Disputed_candidate_is_not_published()
    {
        var h = new Harness();
        h.SetCandidates(CapturedTx(srId: 4, txId: 40));
        h.SetEligibility(NotEligible(4, status: 41, hasOpenDispute: true)); // Completed but disputed

        await h.Job.ExecuteAsync(CancellationToken.None);

        await h.Publisher.DidNotReceive().PublishAsync(Arg.Any<ServiceRequestCompletedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Remote_call_failure_publishes_nothing_for_the_whole_batch()
    {
        var h = new Harness();
        h.SetCandidates(CapturedTx(srId: 5, txId: 50), CapturedTx(srId: 6, txId: 60));
        h.RemoteCall.GetReleaseEligibilityAsync(
                Arg.Any<GetServiceRequestReleaseEligibilityRemoteCallRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("servicerequest unreachable"));

        var act = () => h.Job.ExecuteAsync(CancellationToken.None);

        await act.Should().NotThrowAsync(); // the job itself must not throw/crash the scheduler
        await h.Publisher.DidNotReceive().PublishAsync(Arg.Any<ServiceRequestCompletedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Mixed_batch_publishes_only_the_eligible_candidate()
    {
        var h = new Harness();
        h.SetCandidates(CapturedTx(srId: 7, txId: 70), CapturedTx(srId: 8, txId: 80), CapturedTx(srId: 9, txId: 90));
        h.SetEligibility(
            Eligible(7, status: 41),          // Completed → publish
            NotEligible(8, status: 30),       // InProgress → skip
            NotEligible(9, status: 99 /* Closed */, hasOpenDispute: true)); // disputed → skip

        await h.Job.ExecuteAsync(CancellationToken.None);

        await h.Publisher.Received(1).PublishAsync(
            Arg.Is<ServiceRequestCompletedMessage>(m => m.ServiceRequestId == 7), Arg.Any<CancellationToken>());
        await h.Publisher.DidNotReceive().PublishAsync(
            Arg.Is<ServiceRequestCompletedMessage>(m => m.ServiceRequestId == 8), Arg.Any<CancellationToken>());
        await h.Publisher.DidNotReceive().PublishAsync(
            Arg.Is<ServiceRequestCompletedMessage>(m => m.ServiceRequestId == 9), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task No_candidates_does_not_call_the_remote_call()
    {
        var h = new Harness();
        h.SetCandidates(); // empty

        await h.Job.ExecuteAsync(CancellationToken.None);

        await h.RemoteCall.DidNotReceive().GetReleaseEligibilityAsync(
            Arg.Any<GetServiceRequestReleaseEligibilityRemoteCallRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refit_reads_named_and_numeric_SR_status_and_missing_SR()
    {
        using var payload = new StringContent("""
            {"items":[
                {"serviceRequestId":1,"exists":true,"status":"Cancelled","isReleaseEligible":false,"hasOpenDispute":false},
                {"serviceRequestId":2,"exists":true,"status":"Completed","isReleaseEligible":true,"hasOpenDispute":false},
                {"serviceRequestId":3,"exists":true,"status":99,"isReleaseEligible":true,"hasOpenDispute":false},
                {"serviceRequestId":4,"exists":false,"isReleaseEligible":false,"hasOpenDispute":false}
            ]}
            """);
        var response = await Aizen.Core.RemoteCall.Extensions.BuilderExtensions.AizenRefitSettings
            .ContentSerializer.FromHttpContentAsync<GetServiceRequestReleaseEligibilityRemoteCallResponse>(payload);
        response!.Items.Select(row => row.Status).Should().Equal(
            ServiceRequestStatus.Cancelled, ServiceRequestStatus.Completed, ServiceRequestStatus.Closed, null);
        var h = new Harness();
        h.SetCandidates(CapturedTx(1, 10), CapturedTx(2, 20), CapturedTx(3, 30), CapturedTx(4, 40));
        h.SetEligibility(response.Items.ToArray());
        await h.Job.ExecuteAsync(CancellationToken.None);
        foreach (var id in new long[] { 2, 3 })
            await h.Publisher.Received(1).PublishAsync(
                Arg.Is<ServiceRequestCompletedMessage>(m => m.ServiceRequestId == id), Arg.Any<CancellationToken>());
        await h.Publisher.Received(2).PublishAsync(Arg.Any<ServiceRequestCompletedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Conflicting_eligibility_fails_closed()
    {
        var h = new Harness();
        h.SetCandidates(CapturedTx(1, 10), CapturedTx(2, 20), CapturedTx(3, 30));
        h.SetEligibility(Eligible(1, 30),
            new() { ServiceRequestId = 2, Exists = false, IsReleaseEligible = true, HasOpenDispute = false },
            new() { ServiceRequestId = 3, Exists = true, IsReleaseEligible = true, HasOpenDispute = false });
        await h.Job.ExecuteAsync(CancellationToken.None);
        await h.Publisher.DidNotReceive().PublishAsync(Arg.Any<ServiceRequestCompletedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Duplicate_response_rows_do_not_trigger_release()
    {
        var h = new Harness();
        h.SetCandidates(CapturedTx(1, 10));
        h.SetEligibility(Eligible(1), Eligible(1));
        await h.Job.ExecuteAsync(CancellationToken.None);
        await h.Publisher.DidNotReceive().PublishAsync(Arg.Any<ServiceRequestCompletedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Missing_dispute_field_cannot_be_interpreted_as_clearance()
    {
        using var payload = new StringContent("""
            {"items":[{"serviceRequestId":1,"exists":true,"status":"Closed","isReleaseEligible":true}]}
            """);
        await Assert.ThrowsAsync<System.Text.Json.JsonException>(() =>
            Aizen.Core.RemoteCall.Extensions.BuilderExtensions.AizenRefitSettings
                .ContentSerializer.FromHttpContentAsync<GetServiceRequestReleaseEligibilityRemoteCallResponse>(payload));
    }
}
