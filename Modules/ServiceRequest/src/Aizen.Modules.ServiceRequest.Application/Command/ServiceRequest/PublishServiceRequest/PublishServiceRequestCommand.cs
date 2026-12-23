using Aizen.Core.CQRS.Message;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

[DocumentationInfo("Publish service request command", "Transitions a draft service request to Open status, making it visible to providers.")]
public sealed class PublishServiceRequestCommand : AizenCommand<UpdateServiceRequestResponse>
{
    public long ServiceRequestId { get; }
    [System.Text.Json.Serialization.JsonIgnore]
    public WriteTiming? Timing { get; init; }

    internal (string Country, string City)? ValidatedLocation { get; set; }

    public PublishServiceRequestCommand(long serviceRequestId) => ServiceRequestId = serviceRequestId;
}
