using System.Diagnostics;
using System.Reflection;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.ServiceRequest;
using Aizen.Bff.Marine.Participant.Mobile.Application.ServiceRequest;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using Aizen.Core.Infrastructure.Api;
using Aizen.Modules.ServiceRequest.Abstraction.Dto;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Microsoft.Extensions.Logging;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class RequestTimingTests
{
    public class Api : DispatchProxy
    {
        protected override object Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "Create" => Create(),
            "Publish" => Task.FromResult<AizenApiResponse<UpdateServiceRequestResponse>>(null!),
            "GetDetail" => Task.FromResult<AizenApiResponse<GetServiceRequestDetailResponse>>(null!),
            _ => throw new InvalidOperationException(method.Name)
        };

        private static async Task<AizenApiResponse<CreateServiceRequestResponse>> Create()
        {
            await Task.Delay(1050);
            return new(AizenResponseHeader.Success(), new(new ServiceRequestDto
                { Id = 19, RequestCode = "SR-PRIVATE", Title = "private title" }));
        }
    }

    private sealed class Sink : ILogger<CreateMobileServiceRequestCommandHandler>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<T>(T state) where T : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<T>(LogLevel level, EventId id, T state, Exception? ex, Func<T, Exception?, string> format)
            => Messages.Add(format(state, ex));
    }

    [Fact]
    public async Task SlowCreateReportsPhasesWithoutPayload()
    {
        using var activity = new Activity("request").SetIdFormat(ActivityIdFormat.W3C).Start();
        var log = new Sink();
        var handler = new CreateMobileServiceRequestCommandHandler(
            new FakeParticipantProfileResolver(9), DispatchProxy.Create<IServiceRequestRemoteCall, Api>(),
            null!, null!, null!, log);
        var result = await handler.Handle(new CreateMobileServiceRequestCommand(new()
        {
            Title = "private title", VesselId = 7, ServiceCategoryCode = "MOTOR_MAINTENANCE",
            LocationLatitude = 38, LocationLongitude = 27, LocationCityCode = "35", Publish = true
        }), default);
        Assert.Equal(19, result!.Id);
        var line = Assert.Single(log.Messages);
        Assert.Contains(activity.TraceId.ToString(), line);
        Assert.Contains("createMs=", line);
        Assert.Contains("publishMs=", line);
        Assert.Contains("detailMs=", line);
        Assert.DoesNotContain("private title", line);
        Assert.DoesNotContain("SR-PRIVATE", line);
    }
}
