using System.Reflection;
using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using FluentAssertions;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

/// <summary>bff-marine-mobile/01 decisions 5–7 — the pure status/shape mapping.</summary>
public sealed class MobileAiAssessmentMapperTests
{
    [Theory]
    [InlineData("Created", null, "processing", 2000)]
    [InlineData("Running", null, "processing", 2000)]
    [InlineData("Executing", null, "processing", 2000)]
    [InlineData("OutcomeUnknown", null, "processing", 2000)]
    [InlineData("AwaitingUserInput", null, "needs-answer", null)]
    [InlineData("AwaitingApproval", null, "awaiting-approval", null)]
    [InlineData("Succeeded", 123L, "submitted", null)]
    [InlineData("Succeeded", null, "completed", null)]
    [InlineData("Failed", null, "failed", null)]
    [InlineData("Cancelled", null, "cancelled", null)]
    [InlineData("Expired", null, "expired", null)]
    [InlineData("NeedsAttention", null, "under-review", null)]
    public void MapStatus_EveryModuleStatus_MapsToTheDocumentedMobileStatus(
        string moduleStatus, long? serviceRequestId, string expectedStatus, int? expectedPollAfterMs)
    {
        var (status, pollAfterMs, isUnknown) = MobileAiAssessmentMapper.MapStatus(moduleStatus, serviceRequestId);

        status.Should().Be(expectedStatus);
        pollAfterMs.Should().Be(expectedPollAfterMs);
        isUnknown.Should().BeFalse();
    }

    [Fact]
    public void MapStatus_UnknownModuleStatus_MapsToProcessing_AndIsFlaggedUnknown()
    {
        var (status, pollAfterMs, isUnknown) = MobileAiAssessmentMapper.MapStatus("SomeFutureStatus", null);

        status.Should().Be("processing");
        pollAfterMs.Should().Be(2000);
        isUnknown.Should().BeTrue();
    }

    [Fact]
    public void PollAfterMs_IsNeverSet_ForAnyNonProcessingStatus()
    {
        foreach (var status in MobileAiAssessmentMapper.KnownModuleStatuses.Where(s => s != "Created" && s != "Running" && s != "Executing" && s != "OutcomeUnknown"))
        {
            var (_, pollAfterMs, _) = MobileAiAssessmentMapper.MapStatus(status, null);
            pollAfterMs.Should().BeNull($"status {status} is not a processing state");
        }
    }

    [Fact]
    public void Map_FullAssessment_ProjectsEveryDecision6Field()
    {
        var module = new MiGetAssessmentResponseDto(
            RunId: 7, VesselId: 55, CreatedAtUtc: new DateTime(2025, 12, 31), Status: "AwaitingApproval",
            Questions: null,
            Assessment: new MiAssessmentDto(
                AssessmentId: 1, Language: "en", Summary: "Engine noise", ServiceCategoryCode: "MOTOR_MAINTENANCE",
                Urgency: "Medium",
                Safety: new MiSafetyDto("Caution", "Stop the engine"),
                LikelyCauses: new List<MiLikelyCauseDto> { new("Loose belt", "High", new List<string> { "EVID_1" }) },
                Proposal: new MiProposalDto("Check engine", "desc", "MOTOR_MAINTENANCE", "Normal", "IST", "Marina A"),
                ProposalEditedByOwner: true, Confidence: 0.9, ProposalVersion: 2,
                ServiceRequestId: null, LastActionError: "sr-validation-failed"),
            FailureCode: null, ApprovalExpiresAtUtc: new DateTime(2026, 1, 1));

        var dto = MobileAiAssessmentMapper.Map(module, categoryName: "Motor Maintenance");

        dto.RunId.Should().Be(7);
        dto.VesselId.Should().Be(55);
        dto.Status.Should().Be("awaiting-approval");
        dto.CreatedAtUtc.Should().Be(new DateTime(2025, 12, 31));
        dto.ApprovalExpiresAtUtc.Should().Be(new DateTime(2026, 1, 1));
        dto.Category!.Code.Should().Be("MOTOR_MAINTENANCE");
        dto.Category.Name.Should().Be("Motor Maintenance");
        dto.Safety!.Level.Should().Be("Caution");
        dto.Safety.Notice.Should().Be("Stop the engine", "MI has no distinct notice field — mirrors Advice");
        dto.LikelyCauses.Should().ContainSingle(c => c.Title == "Loose belt");
        dto.Proposal!.CategoryCode.Should().Be("MOTOR_MAINTENANCE");
        dto.Proposal.Version.Should().Be(2);
        dto.ProposalEditedByOwner.Should().BeTrue();
        dto.LastActionError.Should().Be("sr-validation-failed");
    }

    [Fact]
    public void Map_VesselIdAndCreatedAtUtc_PassThroughDirectlyFromTheModuleResponse()
    {
        var createdAt = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        var module = new MiGetAssessmentResponseDto(1, 42, createdAt, "Running", null, null, null, null);

        var dto = MobileAiAssessmentMapper.Map(module, categoryName: null);

        dto.VesselId.Should().Be(42);
        dto.CreatedAtUtc.Should().Be(createdAt);
    }

    [Fact]
    public void IsTerminal_OnlyTrueForTheFiveTerminalMobileStatuses()
    {
        var terminal = new[] { "submitted", "completed", "failed", "cancelled", "expired" };
        var nonTerminal = new[] { "processing", "needs-answer", "awaiting-approval", "under-review" };

        foreach (var s in terminal) MobileAiAssessmentMapper.IsTerminal(s).Should().BeTrue(s);
        foreach (var s in nonTerminal) MobileAiAssessmentMapper.IsTerminal(s).Should().BeFalse(s);
    }

    [Fact]
    public void Processing_ProjectsOnlyRunIdAndStatus_NothingElse()
    {
        var dto = MobileAiAssessmentMapper.Processing(99);

        dto.RunId.Should().Be(99);
        dto.Status.Should().Be("processing");
        dto.PollAfterMs.Should().Be(2000);
        dto.Proposal.Should().BeNull();
        dto.Category.Should().BeNull();
    }

    /// <summary>Decision 6's explicit forbidden list: model id, prompt id/version, confidence, executor/lease
    /// data, owner id, raw module enums as numbers, the training example, ledger/cost data.</summary>
    [Fact]
    public void MobileAiAssessmentDto_NeverExposesAForbiddenField()
    {
        var forbiddenNameFragments = new[]
        {
            "ModelId", "PromptId", "PromptVersion", "Confidence", "Executor", "Lease", "OwnerUserId", "UserId",
            "TrainingExample", "Ledger", "Cost",
        };

        var properties = typeof(MobileAiAssessmentDto).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name);

        foreach (var name in properties)
        {
            foreach (var forbidden in forbiddenNameFragments)
            {
                name.Should().NotContain(forbidden, $"'{name}' must not resemble forbidden field '{forbidden}'");
            }
        }
    }

    [Fact]
    public void MobileAiAssessmentDto_HasNoEnumProperties_EverythingIsAStringOrPrimitive()
    {
        // Decision 6: "raw module enums as numbers" must never appear — enforced structurally by never
        // declaring a C# enum property at all (every status/level/priority field is a plain string).
        var properties = typeof(MobileAiAssessmentDto).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        properties.Should().NotContain(p => p.PropertyType.IsEnum);
    }
}
