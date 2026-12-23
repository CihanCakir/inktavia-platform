using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateMarineIntelligenceServiceRequest;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Modules.ServiceRequest.Application.Publication;

public static class PublicationRegistration
{
    public static void AddRequestPublication(this IServiceCollection services)
    {
        services.AddScoped<RequestPublication>();
        services.AddSingleton<PublicationSignal>();
        services.AddScoped<IPublicationTransport, PublicationTransport>();
        services.AddScoped<PublicationBatch>();
        services.AddHostedService<PublicationWorker>();
        Wrap<CreateServiceRequestCommand, CreateServiceRequestResponse>();
        Wrap<CancelServiceRequestCommand, CancelServiceRequestResponse>();
        Wrap<PublishServiceRequestCommand, UpdateServiceRequestResponse>();
        Wrap<CreateMarineIntelligenceServiceRequestCommand, CreateMarineIntelligenceServiceRequestResult>();

        void Wrap<T, TResult>() where T : notnull =>
            services.AddScoped<IPipelineBehavior<T, TResult>, PublicationAfterCommit<T, TResult>>();
    }
}
