using Aizen.Core.CQRS.Message;
using Aizen.Modules.ServiceRequest.Abstraction.Request.ServiceRequest;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

[DocumentationInfo("Create service request command", "Carries the payload to create a new service request.")]
public sealed class CreateServiceRequestCommand : AizenCommand<CreateServiceRequestResponse>
{
    public CreateServiceRequestRequest Request { get; }
    [System.Text.Json.Serialization.JsonIgnore]
    public WriteTiming? Timing { get; init; }

    internal (string Country, string City)? ValidatedLocation { get; set; }

    public CreateServiceRequestCommand(CreateServiceRequestRequest request) => Request = request;
}
