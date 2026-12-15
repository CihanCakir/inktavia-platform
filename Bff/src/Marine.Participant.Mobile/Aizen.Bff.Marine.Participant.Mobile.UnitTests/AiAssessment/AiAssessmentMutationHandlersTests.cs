using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

/// <summary>bff-marine-mobile/01 — answer/edit/approve/reject: module 409 codes passed through verbatim, and
/// the 202-style actions (answer, approve) return the honest "processing" projection rather than re-fetching a
/// possibly-stale status (see MobileAiAssessmentMapper.Processing).</summary>
public sealed class AiAssessmentMutationHandlersTests
{
    private static MobileAiAssessmentReader Reader(FakeMarineIntelligenceRemoteCall mi, FakeMobileAiStartRateLimiter? rl = null) =>
        new(mi, rl ?? new FakeMobileAiStartRateLimiter(), new FakeMobileAiCategoryNameResolver(), NullLogger<MobileAiAssessmentReader>.Instance);

    private static HttpContextAccessor HttpAccessor() => new() { HttpContext = new DefaultHttpContext() };

    [Fact]
    public async Task Answer_ModuleConflict_PassesTheModuleCodeThrough_Verbatim()
    {
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            AnswerResponse = await MiApiResponseFactory.ConflictAsync<MiRunRefDto>("invalid-run-state", "Run 1 is not awaiting clarification."),
        };
        var handler = new AnswerMobileAiAssessmentCommandHandler(new FakeParticipantProfileResolver(100), mi);

        var act = () => handler.Handle(
            new AnswerMobileAiAssessmentCommand(1, new MobileAnswerAiAssessmentRequest { Answers = new List<string> { "yes" } }),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<MobileAiAssessmentException>();
        ex.Which.HttpStatusCode.Should().Be(409);
        ex.Which.Code.Should().Be("invalid-run-state");
    }

    [Fact]
    public async Task Answer_Success_ReturnsProcessing_WithoutReFetching()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { AnswerResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(1)) };
        var handler = new AnswerMobileAiAssessmentCommandHandler(new FakeParticipantProfileResolver(100), mi);

        var result = await handler.Handle(
            new AnswerMobileAiAssessmentCommand(1, new MobileAnswerAiAssessmentRequest { Answers = new List<string> { "yes" } }),
            CancellationToken.None);

        result!.Status.Should().Be("processing");
        mi.GetAssessmentCallCount.Should().Be(0, "answer is fire-and-forget — it must not re-fetch");
    }

    [Fact]
    public async Task Answer_TooManyAnswers_IsRejected_BeforeAnyRemoteCall()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { AnswerResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(1)) };
        var handler = new AnswerMobileAiAssessmentCommandHandler(new FakeParticipantProfileResolver(100), mi);

        var act = () => handler.Handle(
            new AnswerMobileAiAssessmentCommand(1, new MobileAnswerAiAssessmentRequest { Answers = new List<string> { "a", "b", "c", "d" } }),
            CancellationToken.None);

        await act.Should().ThrowAsync<Aizen.Core.Infrastructure.Exception.AizenBusinessException>();
    }

    [Fact]
    public async Task Approve_ModuleConflict_PassesProposalChangedThrough()
    {
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            ApproveResponse = await MiApiResponseFactory.ConflictAsync<MiRunRefDto>("proposal-changed", "The proposal has changed since you last saw it."),
        };
        var handler = new ApproveMobileAiProposalCommandHandler(new FakeParticipantProfileResolver(100), mi);

        var act = () => handler.Handle(
            new ApproveMobileAiProposalCommand(1, new MobileApproveAiProposalRequest { ProposalVersion = 1 }), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<MobileAiAssessmentException>();
        ex.Which.Code.Should().Be("proposal-changed");
    }

    [Fact]
    public async Task Approve_Success_ReturnsProcessing_WithoutReFetching()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { ApproveResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(1)) };
        var handler = new ApproveMobileAiProposalCommandHandler(new FakeParticipantProfileResolver(100), mi);

        var result = await handler.Handle(
            new ApproveMobileAiProposalCommand(1, new MobileApproveAiProposalRequest { ProposalVersion = 1 }), CancellationToken.None);

        result!.Status.Should().Be("processing");
        mi.GetAssessmentCallCount.Should().Be(0);
    }

    [Fact]
    public async Task Approve_InvalidVersion_IsRejected_BeforeAnyRemoteCall()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { ApproveResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(1)) };
        var handler = new ApproveMobileAiProposalCommandHandler(new FakeParticipantProfileResolver(100), mi);

        var act = () => handler.Handle(
            new ApproveMobileAiProposalCommand(1, new MobileApproveAiProposalRequest { ProposalVersion = 0 }), CancellationToken.None);

        await act.Should().ThrowAsync<Aizen.Core.Infrastructure.Exception.AizenBusinessException>();
    }

    [Fact]
    public async Task Edit_Success_ReFetches_AndReturnsTheRealCurrentState()
    {
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            EditResponse = MiApiResponseFactory.Success(new MiRunRefDto(1)),
            GetResponse = MiApiResponseFactory.Success(new MiGetAssessmentResponseDto(
                1, 55, DateTime.UtcNow, "AwaitingApproval", null,
                new MiAssessmentDto(1, "en", null, "MOTOR_MAINTENANCE", null, null, null,
                    new MiProposalDto("New title", null, "MOTOR_MAINTENANCE", "Normal", null, null), true, null, 2, null, null),
                null, null)),
        };
        var handler = new EditMobileAiProposalCommandHandler(
            new FakeParticipantProfileResolver(100), new FakeParticipantIdentityHolder(7, 100), mi,
            Reader(mi), HttpAccessor());

        var result = await handler.Handle(
            new EditMobileAiProposalCommand(1, new MobileEditAiProposalRequest
            {
                Title = "New title", CategoryCode = "MOTOR_MAINTENANCE", Priority = "Normal",
            }),
            CancellationToken.None);

        result!.Proposal!.Title.Should().Be("New title");
        result.ProposalEditedByOwner.Should().BeTrue();
        mi.GetAssessmentCallCount.Should().Be(1, "edit commits synchronously — a re-fetch reflects the real state");
    }

    [Fact]
    public async Task Edit_ModuleConflict_PassesProposalLockedThrough()
    {
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            EditResponse = await MiApiResponseFactory.ConflictAsync<MiRunRefDto>("proposal-locked", "An approval is already pending."),
        };
        var handler = new EditMobileAiProposalCommandHandler(
            new FakeParticipantProfileResolver(100), new FakeParticipantIdentityHolder(7, 100), mi,
            Reader(mi), HttpAccessor());

        var act = () => handler.Handle(
            new EditMobileAiProposalCommand(1, new MobileEditAiProposalRequest
            {
                Title = "New title", CategoryCode = "MOTOR_MAINTENANCE", Priority = "Normal",
            }),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<MobileAiAssessmentException>();
        ex.Which.Code.Should().Be("proposal-locked");
    }

    [Fact]
    public async Task Edit_TooLongTitle_IsRejected_BeforeAnyRemoteCall()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { EditResponse = MiApiResponseFactory.Success(new MiRunRefDto(1)) };
        var handler = new EditMobileAiProposalCommandHandler(
            new FakeParticipantProfileResolver(100), new FakeParticipantIdentityHolder(7, 100), mi,
            Reader(mi), HttpAccessor());

        var act = () => handler.Handle(
            new EditMobileAiProposalCommand(1, new MobileEditAiProposalRequest
            {
                Title = new string('x', 121), CategoryCode = "MOTOR_MAINTENANCE", Priority = "Normal",
            }),
            CancellationToken.None);

        await act.Should().ThrowAsync<Aizen.Core.Infrastructure.Exception.AizenBusinessException>();
    }

    [Fact]
    public async Task Reject_Success_ReFetches_AndReflectsCancelled_AndFreesTheActiveSlot()
    {
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            RejectResponse = MiApiResponseFactory.Success(new MiRunRefDto(1)),
            GetResponse = MiApiResponseFactory.Success(new MiGetAssessmentResponseDto(1, 55, DateTime.UtcNow, "Cancelled", null, null, null, null)),
        };
        var rateLimiter = new FakeMobileAiStartRateLimiter();
        var handler = new RejectMobileAiProposalCommandHandler(
            new FakeParticipantProfileResolver(100), new FakeParticipantIdentityHolder(7, 100), mi,
            Reader(mi, rateLimiter), HttpAccessor());

        var result = await handler.Handle(new RejectMobileAiProposalCommand(1), CancellationToken.None);

        result!.Status.Should().Be("cancelled");
        rateLimiter.TerminalRunIds.Should().Contain(1);
    }

    [Fact]
    public async Task Reject_NotFound_IsRejectedWith404()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { RejectResponse = await MiApiResponseFactory.NotFoundAsync<MiRunRefDto>() };
        var handler = new RejectMobileAiProposalCommandHandler(
            new FakeParticipantProfileResolver(100), new FakeParticipantIdentityHolder(7, 100), mi,
            Reader(mi), HttpAccessor());

        var act = () => handler.Handle(new RejectMobileAiProposalCommand(1), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<MobileAiAssessmentException>();
        ex.Which.HttpStatusCode.Should().Be(404);
    }
}
