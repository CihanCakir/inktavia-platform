using System.Reflection;
using Autofac.Core;
using Autofac.Core.Resolving.Pipeline;
using FluentValidation;
using ImpromptuInterface;
using Aizen.Core.Cache.Abstraction;
using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.Data.Mongo.Repository;
using Aizen.Core.EFCore;
using Aizen.Core.IOC.Abstraction.Service;
using Aizen.Core.RemoteCall.Abstraction;
using Aizen.Core.UnitOfWork.Abstraction;

namespace Aizen.Core.IOC;

public class AizenServiceMiddleware : IResolveMiddleware
{
    // DeclaredOnly is required: AizenServiceDecorator<T> derives from DispatchProxy, which has its own static
    // Create<T, TProxy>() — without DeclaredOnly, GetMethod would see two "Create" overloads (the inherited one
    // and AizenServiceDecorator<T>.Create(TDecorated)) and throw AmbiguousMatchException. NonPublic is included
    // to match the original helper's search scope.
    private const BindingFlags StaticDeclaredFlags =
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public PipelinePhase Phase => PipelinePhase.Activation;

    private readonly Type[] serviceTypes =
    {
        typeof(IAizenUnitOfWork<>),
        typeof(IAizenUnitOfWork),
        typeof(IAizenRepository<>),
        typeof(IAizenMongoRepository<>),
        
        typeof(IAizenRemoteCall),
        
        typeof(IAizenServiceTransient),
        typeof(IAizenServiceScope),
        typeof(IAizenServiceSingleton),
        
        typeof(IAizenDistributedCache),
        typeof(IAizenMemoryCache),
        typeof(IAizenCQRSProcessor),
        typeof(IValidator<>)
    };

    public void Execute(ResolveRequestContext context, Action<ResolveRequestContext> next)
    {
        // Before Activation

        next(context);

        // After Activation

        if (context.Service is TypedService service)
        {
            var serviceType = service.ServiceType;
            if (serviceType.IsInterface &&
                serviceTypes.Any(x => IsAssignableToGenericType(serviceType, x) || serviceType.IsAssignableTo(x)))
            {
                var decoratedServiceType = typeof(AizenServiceDecorator<>).MakeGenericType(serviceType);
                var decoratedService = decoratedServiceType.GetMethod("Create", StaticDeclaredFlags)
                    .Invoke(null, new[] {context.Instance});
                var decoratedServiceAsInterface = Impromptu.DynamicActLike(decoratedService, serviceType);
                context.Instance = decoratedServiceAsInterface;
            }
        }
    }

    private static bool IsAssignableToGenericType(Type givenType, Type genericType)
    {
        var interfaceTypes = givenType.GetInterfaces();

        foreach (var it in interfaceTypes)
        {
            if (it.IsGenericType && it.GetGenericTypeDefinition() == genericType)
                return true;
        }

        if (givenType.IsGenericType && givenType.GetGenericTypeDefinition() == genericType)
            return true;

        Type baseType = givenType.BaseType;
        if (baseType == null) return false;

        return IsAssignableToGenericType(baseType, genericType);
    }
}