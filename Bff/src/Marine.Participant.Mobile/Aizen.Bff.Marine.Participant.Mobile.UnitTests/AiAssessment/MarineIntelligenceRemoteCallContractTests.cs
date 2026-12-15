using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Core.RemoteCall.Extensions;
using FluentAssertions;
using Refit;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

/// <summary>
/// bff-marine-mobile/01 scope — the typed-body rule: no <c>object</c>/<c>JsonElement</c> parameters anywhere on
/// <see cref="IMarineIntelligenceRemoteCall"/>, and request DTOs actually round-trip through the real Refit
/// pipeline (the shared <c>AizenRefitSettings</c> serializer this BFF registers every client with).
/// </summary>
public sealed class MarineIntelligenceRemoteCallContractTests
{
    [Fact]
    public void NoMethod_TakesAnObjectOrJsonElementParameter()
    {
        var methods = typeof(IMarineIntelligenceRemoteCall).GetMethods(BindingFlags.Public | BindingFlags.Instance);

        foreach (var method in methods)
        {
            foreach (var parameter in method.GetParameters())
            {
                parameter.ParameterType.Should().NotBe(typeof(object), $"{method.Name}({parameter.Name})");
                parameter.ParameterType.Name.Should().NotBe("JsonElement", $"{method.Name}({parameter.Name})");
            }
        }
    }

    [Fact]
    public async Task StartAssessment_RequestBody_RoundTripsThroughTheRealRefitSerializer()
    {
        var capturingHandler = new CapturingHandler(new HttpResponseMessage(HttpStatusCode.Accepted)
        {
            Content = JsonContent.Create(new MiRunRefDto(101)),
        });
        var httpClient = new HttpClient(capturingHandler) { BaseAddress = new Uri("http://marine-intelligence-api") };
        var client = RestService.For<IMarineIntelligenceRemoteCall>(httpClient, BuilderExtensions.AizenRefitSettings);

        var request = new MiStartAssessmentRemoteRequest(VesselId: 42, ProblemText: "Engine noise", Language: "tr");
        var response = await client.StartAssessment(request);

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        response.Content!.RunId.Should().Be(101);

        var sentBody = System.Text.Json.JsonSerializer.Deserialize<MiStartAssessmentRemoteRequest>(
            capturingHandler.CapturedBody!, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        sentBody!.VesselId.Should().Be(42);
        sentBody.ProblemText.Should().Be("Engine noise");
        sentBody.Language.Should().Be("tr");
    }

    private sealed class CapturingHandler : DelegatingHandler
    {
        private readonly HttpResponseMessage _response;
        public string? CapturedBody { get; private set; }

        public CapturingHandler(HttpResponseMessage response) => _response = response;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Refit streams the body via a PushStreamContent that is disposed right after this returns — the
            // content must be read to a string HERE, not kept for later via the request reference.
            if (request.Content is not null)
                CapturedBody = await request.Content.ReadAsStringAsync(cancellationToken);
            return _response;
        }
    }
}
