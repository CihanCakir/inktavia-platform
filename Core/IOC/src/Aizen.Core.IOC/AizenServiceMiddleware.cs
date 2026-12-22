using System.Reflection;
using Autofac.Core;
using Autofac.Core.Resolving.Pipeline;
using FluentValidation;
using System.Runtime.CompilerServices;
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
    // Only cache activation plans, never the current scope or any resolved service.
    private static readonly ConditionalWeakTable<Type, Func<object, object>> Plans = new();

    public PipelinePhase Phase => PipelinePhase.Activation;

    private static readonly Type[] ServiceTypes =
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
        next(context);

        if (context.Service is TypedService service && service.ServiceType.IsInterface)
            context.Instance = Plans.GetValue(service.ServiceType, BuildPlan)(context.Instance!);
    }

    private static Func<object, object> BuildPlan(Type type)
    {
        if (!ServiceTypes.Any(marker => IsAssignableToGenericType(type, marker) || type.IsAssignableTo(marker)))
            return static instance => instance;

        return typeof(AizenServiceMiddleware)
            .GetMethod(nameof(Decorate), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(type)
            .CreateDelegate<Func<object, object>>();
    }

    // DispatchProxy already implements T, including inherited interfaces.
    private static object Decorate<T>(object instance) where T : class =>
        AizenServiceDecorator<T>.Create((T)instance);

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

        Type? baseType = givenType.BaseType;
        if (baseType == null) return false;

        return IsAssignableToGenericType(baseType, genericType);
    }
}