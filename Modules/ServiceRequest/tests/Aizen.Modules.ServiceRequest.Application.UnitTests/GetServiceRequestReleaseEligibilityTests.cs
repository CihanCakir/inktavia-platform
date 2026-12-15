using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Application.Query.ServiceRequest.GetServiceRequestReleaseEligibility;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using Aizen.Modules.ServiceRequest.Domain.ReadModel;
using FluentAssertions;
using NSubstitute;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

/// <summary>
/// payment-01 — the SR-side release-eligibility query backing Payment's auto-release safety-net job. The handler's
/// status-mapping and open-dispute flag, plus the request validator.
/// </summary>
public sealed class GetServiceRequestReleaseEligibilityTests
{
    private static GetServiceRequestReleaseEligibilityQueryHandler Handler(
        IReadOnlyList<ServiceRequestReleaseEligibilityRow> rows)
    {
        var repo = Substitute.For<IServiceRequestRepository>();
        repo.GetReleaseEligibilityAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>())
            .Returns(rows);
        return new GetServiceRequestReleaseEligibilityQueryHandler(repo);
    }

    [Theory]
    [InlineData(ServiceRequestStatus.Completed, true)]
    [InlineData(ServiceRequestStatus.Closed, true)]
    [InlineData(ServiceRequestStatus.InProgress, false)]
    [InlineData(ServiceRequestStatus.WaitingForOwnerApproval, false)]
    [InlineData(ServiceRequestStatus.DisputeResolved, false)]
    [InlineData(ServiceRequestStatus.Cancelled, false)]
    public async Task IsReleaseEligible_true_only_for_Completed_or_Closed_without_open_dispute(
        ServiceRequestStatus status, bool expectedEligible)
    {
        var rows = new[] { new ServiceRequestReleaseEligibilityRow { Id = 1, Status = status, HasOpenDispute = false } };
        var handler = Handler(rows);

        var result = await handler.Handle(new GetServiceRequestReleaseEligibilityQuery(new long[] { 1 }), default);

        result!.Items.Should().ContainSingle();
        var item = result.Items[0];
        item.Exists.Should().BeTrue();
        item.Status.Should().Be(status);
        item.IsReleaseEligible.Should().Be(expectedEligible);
    }

    [Fact]
    public async Task Open_dispute_overrides_an_otherwise_eligible_status()
    {
        var rows = new[]
        {
            new ServiceRequestReleaseEligibilityRow { Id = 1, Status = ServiceRequestStatus.Completed, HasOpenDispute = true },
        };
        var handler = Handler(rows);

        var result = await handler.Handle(new GetServiceRequestReleaseEligibilityQuery(new long[] { 1 }), default);

        var item = result!.Items.Single();
        item.HasOpenDispute.Should().BeTrue();
        item.IsReleaseEligible.Should().BeFalse();
    }

    [Fact]
    public async Task Missing_id_reports_Exists_false_and_not_eligible()
    {
        var handler = Handler(Array.Empty<ServiceRequestReleaseEligibilityRow>());

        var result = await handler.Handle(new GetServiceRequestReleaseEligibilityQuery(new long[] { 999 }), default);

        var item = result!.Items.Single();
        item.ServiceRequestId.Should().Be(999);
        item.Exists.Should().BeFalse();
        item.Status.Should().BeNull();
        item.IsReleaseEligible.Should().BeFalse();
    }

    [Fact]
    public async Task Mixed_batch_maps_each_id_independently()
    {
        var rows = new[]
        {
            new ServiceRequestReleaseEligibilityRow { Id = 1, Status = ServiceRequestStatus.Completed, HasOpenDispute = false },
            new ServiceRequestReleaseEligibilityRow { Id = 2, Status = ServiceRequestStatus.InProgress, HasOpenDispute = false },
        };
        var handler = Handler(rows);

        var result = await handler.Handle(new GetServiceRequestReleaseEligibilityQuery(new long[] { 1, 2, 3 }), default);

        result!.Items.Should().HaveCount(3);
        result.Items.Single(i => i.ServiceRequestId == 1).IsReleaseEligible.Should().BeTrue();
        result.Items.Single(i => i.ServiceRequestId == 2).IsReleaseEligible.Should().BeFalse();
        result.Items.Single(i => i.ServiceRequestId == 3).Exists.Should().BeFalse();
    }

    // ── Validator ────────────────────────────────────────────────────────────

    [Fact]
    public void Validator_rejects_empty_id_list()
    {
        var validator = new GetServiceRequestReleaseEligibilityQueryValidator();

        var result = validator.Validate(new GetServiceRequestReleaseEligibilityQuery(Array.Empty<long>()));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_rejects_more_than_100_ids()
    {
        var validator = new GetServiceRequestReleaseEligibilityQueryValidator();
        var ids = Enumerable.Range(1, 101).Select(i => (long)i).ToList();

        var result = validator.Validate(new GetServiceRequestReleaseEligibilityQuery(ids));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_rejects_non_positive_ids()
    {
        var validator = new GetServiceRequestReleaseEligibilityQueryValidator();

        var result = validator.Validate(new GetServiceRequestReleaseEligibilityQuery(new long[] { 1, 0, -5 }));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_rejects_duplicate_ids()
    {
        var validator = new GetServiceRequestReleaseEligibilityQueryValidator();

        var result = validator.Validate(new GetServiceRequestReleaseEligibilityQuery(new long[] { 1, 2, 1 }));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_accepts_1_to_100_distinct_positive_ids()
    {
        var validator = new GetServiceRequestReleaseEligibilityQueryValidator();
        var ids = Enumerable.Range(1, 100).Select(i => (long)i).ToList();

        var result = validator.Validate(new GetServiceRequestReleaseEligibilityQuery(ids));

        result.IsValid.Should().BeTrue();
    }
}
