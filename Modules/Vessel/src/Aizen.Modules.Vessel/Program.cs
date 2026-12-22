using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Infrastructure.UnitOfWork.Extension;
using Aizen.Core.Starter;
using Aizen.Core.Common.Extension;
using Aizen.Core.Domain.Abstraction.Extension;
using Aizen.Core.Data.Mongo.Extensions;
using Aizen.Core.InfoAccessor.Extensions;
using Aizen.Core.Cache.Extension;
using Aizen.Modules.Vessel.Repository;
using Aizen.Modules.Vessel.Repository.Persistence;

var builder = AizenApplicationBuilder.CreateBuilder(new AizenAppInfo
{
    Name = "Vessel",
    Type = AppType.Operation,
    TypeInclude = { AppType.Api, AppType.Worker, AppType.Scheduler }
}, args);

builder.Services.AddAizenUnitOfWork<VesselDbContext>(builder.Configuration, "Vessel", options =>
{
    options.UseMigration = true;
    options.MigrationAssembly = "Aizen.Modules.Vessel.Repository";
    options.UseLazyLoadingProxies = false;
});

builder.Services.AddAizenCache(builder.Configuration);
builder.Services.AddAizenMongo(builder.Configuration);
builder.Services.AddAizenInfoAccessor(builder.Configuration);

builder.Services.Configure<ApplicationSettings>(builder.Configuration.GetSection(nameof(ApplicationSettings)));

builder.Services.AddVesselRepository(builder.Configuration).AddVesselServices();

builder.Services.AddVesselMockData(builder.Configuration);

builder.Services.AddAizenErrorLocalization(builder.Configuration, typeof(VesselDbContext).Assembly);

var app = builder.Build();

await app.SeedVesselAsync();

// Prime the same async EF query plan used by the first detail read, before serving
// a burst of requests. A non-generated key avoids reading a customer aggregate.
var stopping = app.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
await using (var scope = app.Services.CreateAsyncScope())
using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping))
{
    deadline.CancelAfter(TimeSpan.FromSeconds(3));
    try
    {
        var repository = scope.ServiceProvider.GetRequiredService<Aizen.Modules.Vessel.Domain.Interface.Repository.IVesselRepository>();
        await repository.GetByIdWithDetailsAsync(-1L, deadline.Token);
    }
    catch (Exception ex) when (!stopping.IsCancellationRequested)
    {
        app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup")
            .LogWarning("Detail query warm-up skipped ({Reason})", ex.GetType().Name);
    }
}

app.Run();