using Aizen.Modules.ServiceRequest.Application.Publication;
using Aizen.Core.Cache.Extension;
using Aizen.Core.Data.Mongo.Extensions;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.InfoAccessor.Extensions;
using Aizen.Core.Infrastructure.UnitOfWork.Extension;
using Aizen.Core.Realtime.Extensions;
using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Core.Starter;
using Aizen.Modules.ServiceRequest.Application.Common;
using Aizen.Modules.ServiceRequest.Application.Realtime;
using Aizen.Modules.ServiceRequest.Hubs;
using Aizen.Modules.ServiceRequest.Realtime;
using Aizen.Modules.ServiceRequest.Repository;
using Aizen.Modules.ServiceRequest.Repository.Persistence;

var builder = AizenApplicationBuilder.CreateBuilder(new AizenAppInfo
{
    Name = "ServiceRequest",
    Type = AppType.Operation,
    TypeInclude = { AppType.Api, AppType.Worker, AppType.Scheduler }
}, args);

builder.Services.AddAizenUnitOfWork<ServiceRequestDbContext>(builder.Configuration, "ServiceRequest", options =>
{
    options.UseMigration = true;
    options.MigrationAssembly = "Aizen.Modules.ServiceRequest.Repository";
    options.UseLazyLoadingProxies = false;
});

builder.Services.AddAizenCache(builder.Configuration);
builder.Services.AddAizenMongo(builder.Configuration);
builder.Services.AddAizenInfoAccessor(builder.Configuration);

builder.Services.AddServiceRequestRepository();
builder.Services.AddServiceRequestServices();
builder.Services.AddScoped<MediatR.IPipelineBehavior<
    Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateServiceRequestCommand,
    Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest.CreateServiceRequestResponse>,
    Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.WriteBoundary<
        Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateServiceRequestCommand,
        Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest.CreateServiceRequestResponse>>();
builder.Services.AddScoped<MediatR.IPipelineBehavior<
    Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.PublishServiceRequestCommand,
    Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest.UpdateServiceRequestResponse>,
    Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.WriteBoundary<
        Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.PublishServiceRequestCommand,
        Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest.UpdateServiceRequestResponse>>();
builder.Services.AddScoped<MediatR.IPipelineBehavior<
    Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateServiceRequestCommand,
    Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest.CreateServiceRequestResponse>,
    Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateCityPreflight>();
builder.Services.AddScoped<MediatR.IPipelineBehavior<
    Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.PublishServiceRequestCommand,
    Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest.UpdateServiceRequestResponse>,
    Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.PublishCityPreflight>();

// BE_WC4b — the WriteCutover flag machinery is gone (Phase-4 complete): the SR module no longer writes sr.Messages
// chat/System rows; the Messaging store is the sole producer, unconditionally.
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.OfferCalculationService>();
// FIX_ASSIGNMENT_ON_ACCEPT — shared create-assignment path (owner auto-accept + manual endpoint; idempotent).
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.ServiceRequestAssignmentCreator>();
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Trip.TripFinalizeService>();   // Phase-2 live trip tracking
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.UnitCodeValidator>();

// ── Pricing attributes (BE-S2) ──
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Pricing.ReferenceDataLookupClient>();
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Pricing.PricingAttributeDefinitionValidator>();
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Pricing.PricingAttributeValidator>();
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Pricing.PricingAttributeSnapshotResolver>();

// ── Travel / mobilization pricing (BE-S4) ──
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Travel.TravelPricingValidator>();
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Travel.TravelPricingSnapshotResolver>();

// ── Offer FX (BE-S3) — submit-time foreign→TRY conversion + point-in-time rate snapshot ──
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Fx.IExchangeRateSource,
    Aizen.Modules.ServiceRequest.Application.Services.Fx.ExchangeRateSource>();
builder.Services.AddScoped<Aizen.Modules.ServiceRequest.Application.Services.Fx.OfferFxResolver>();

builder.Services.AddServiceRequestMockData(builder.Configuration);

builder.Services.AddScoped<ServiceRequestRealtimePublisher>();
builder.Services.AddRequestPublication();

// marine-intelligence/05 decision 6 — the internal MI→SR create endpoint's caller secret. Empty by default:
// the endpoint fails closed with 401 for every caller rather than ever accepting an unauthenticated write.
builder.Services.AddOptions<ServiceRequestInternalCallerOptions>()
    .Bind(builder.Configuration.GetSection(ServiceRequestInternalCallerOptions.SectionName));

builder.Services.AddSingleton<IRealtimeDomainRegistrar, ServiceRequestRealtimeDomainRegistrar>();

builder.Services.AddAizenRealtime(builder.Configuration);
builder.Services.AddDomainHub<ServiceRequestHub>("servicerequest");

var app = builder.Build();

// marine-intelligence/05 decision 6 — warn once at startup (not per-request) if the internal-create caller
// secret is unconfigured; the endpoint itself still fails closed (401) on every call either way.
var internalCallerSecret = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ServiceRequestInternalCallerOptions>>().Value.MiCallerSecret;
if (string.IsNullOrEmpty(internalCallerSecret))
{
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup")
        .LogWarning("ServiceRequest:Internal:MiCallerSecret is not configured — the MarineIntelligence internal create endpoint will reject every call with 401.");
}

app.UseAizenRealtime();

await app.SeedServiceRequestAsync();

// Prime the tracked and detail EF queries, before serving
// a burst of requests. A non-generated key avoids reading a customer aggregate.
var stopping = app.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping))
{
    deadline.CancelAfter(TimeSpan.FromSeconds(3));
    try
    {
        await ServiceRequestReadWarmup.RunAsync(app.Services.GetRequiredService<IServiceScopeFactory>(),
            app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup"), deadline.Token);
    }
    catch (Exception ex) when (!stopping.IsCancellationRequested)
    {
        app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup")
            .LogWarning("ServiceRequest read warm-up incomplete ({Reason})", ex.GetType().Name);
    }
}

app.MapHub<ServiceRequestHub>("/hubs/servicerequest");

app.Run();