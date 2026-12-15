using System.Diagnostics;
using System.Reflection;
using Aizen.Core.Cache.Abstraction;
using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.RemoteCall.Abstraction;

namespace Aizen.Core.IOC;

public class AizenServiceDecorator<TDecorated> : DispatchProxy
{
    // Only these three marker interfaces get a span: they are the calls with real tracing value
    // (CQRS handler dispatch, cache round-trips, outbound remote calls). UnitOfWork/Repository/
    // Validator and the generic Service* markers are decorated for the same reason Elastic wrapped
    // them (a uniform cross-cutting hook), but a span per repository call is low-signal noise — they
    // keep running through this proxy with no span, same as before whenever Elastic had no active
    // transaction to attach a span to.
    //
    // IOC is a lower-level project than Starter (Starter.Api depends on IOC, never the reverse), so
    // these names are plain string literals rather than a reference to
    // Aizen.Core.Starter.Abstraction.Telemetry.AizenTelemetryExtensions, which would be a circular
    // project reference. ActivitySource matching is by name only, so this needs no shared type —
    // just these names kept identical to the AddSource(...) calls in AizenTelemetryExtensions.
    private static readonly ActivitySource? CqrsSource = new("Aizen.CQRS");
    private static readonly ActivitySource? CacheSource = new("Aizen.Cache");
    private static readonly ActivitySource? RemoteCallSource = new("Aizen.RemoteCall");

    private static readonly ActivitySource? Source = ResolveSource();

    private TDecorated _service;

    private static ActivitySource? ResolveSource()
    {
        var t = typeof(TDecorated);
        if (t == typeof(IAizenCQRSProcessor)) return CqrsSource;
        if (t == typeof(IAizenDistributedCache) || t == typeof(IAizenMemoryCache)) return CacheSource;
        if (t == typeof(IAizenRemoteCall)) return RemoteCallSource;
        return null;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (Source is null)
        {
            return targetMethod.Invoke(_service, args);
        }

        var friendlyTypeName = GetReadableTypeName(_service.GetType());
        var friendlyMethodName = GetReadableMethodName(targetMethod);
        var activityName = $"{friendlyTypeName}-{friendlyMethodName}";

        using var activity = Source.StartActivity(activityName, ActivityKind.Internal);
        return targetMethod.Invoke(_service, args);
    }

    public static TDecorated Create(TDecorated decorated)
    {
        object proxy = Create<TDecorated, AizenServiceDecorator<TDecorated>>();
        ((AizenServiceDecorator<TDecorated>)proxy).SetParameters(decorated);

        return (TDecorated)proxy;
    }

    private void SetParameters(TDecorated decorated)
    {
        _service = decorated ?? throw new ArgumentNullException(nameof(decorated));
    }

    public static string GetReadableTypeName(Type type)
    {
        if (type.IsGenericType)
        {
            var genericTypeDefinition = type.GetGenericTypeDefinition();
            var genericTypeArguments = type.GetGenericArguments();

            // Generic tür adını oluşturun
            var genericTypeName = $"{genericTypeDefinition.Name}<";
            genericTypeName += string.Join(",", genericTypeArguments.Select(GetReadableTypeName));
            genericTypeName += ">";

            return genericTypeName;
        }

        return type.Name;
    }

    public static string GetReadableMethodName(MethodInfo methodInfo)
    {
        var methodName = methodInfo.Name;
        if (methodInfo.IsGenericMethod)
        {
            var genericTypeArguments = methodInfo.GetGenericArguments();
            var genericTypeNames = string.Join(",", genericTypeArguments.Select(arg => arg.Name));
            methodName += $"<{genericTypeNames}>";
        }

        return methodName;
    }
}