using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.ServiceRequest.Abstraction.Constants;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using MediatR;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

/// <summary>Validate the remote lookup before entering the transactional command decorator.</summary>
public sealed class CreateCityPreflight(IServiceRequestReferenceDataRemoteCall referenceData)
    : IPipelineBehavior<CreateServiceRequestCommand, CreateServiceRequestResponse>
{
    public async Task<CreateServiceRequestResponse> Handle(CreateServiceRequestCommand command,
        RequestHandlerDelegate<CreateServiceRequestResponse> next, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var request = command.Request;
        var city = request.LocationCityCode;
        // Preserve the existing product gate and failure order on CargoDry orders.
        if (string.IsNullOrWhiteSpace(city) ||
            string.Equals(request.ServiceCategoryCode?.Trim(), ServiceRequestServiceCategoryCodes.CargoDrySupply,
                StringComparison.OrdinalIgnoreCase))
            return await next(cancellationToken);

        var country = request.LocationCountryCode ?? "TR";
        await ValidateAsync(referenceData, country, city);
        cancellationToken.ThrowIfCancellationRequested();
        command.ValidatedLocation = (country, city);
        try
        {
            return await next(cancellationToken);
        }
        finally
        {
            command.ValidatedLocation = null;
        }
    }

    internal static async Task ValidateAsync(IServiceRequestReferenceDataRemoteCall referenceData, string country, string city)
    {
        var result = await referenceData.GetCity(country, city);
        if (result.Body is not { IsActive: true })
            throw new AizenBusinessException($"Location city code '{city}' is not a recognised ReferenceData city.");
    }
}
