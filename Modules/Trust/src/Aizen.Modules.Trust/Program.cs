using Aizen.Core.Cache.Extension;
using Aizen.Core.Common.Extension;
using Aizen.Core.Data.Mongo.Extensions;
using Aizen.Core.Domain.Abstraction.Extension;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.InfoAccessor.Extensions;
using Aizen.Core.Infrastructure.UnitOfWork.Extension;
using Aizen.Core.Starter;
using Aizen.Modules.Trust.Application;
using Aizen.Modules.Trust.Repository;
using Aizen.Modules.Trust.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = AizenApplicationBuilder.CreateBuilder(new AizenAppInfo
{
    Name = "Trust",
    Type = AppType.Operation,
    TypeInclude = { AppType.Api, AppType.Worker },
}, args);

// PostgreSQL (EF Core + unit of work)
builder.Services.AddAizenUnitOfWork<TrustDbContext>(builder.Configuration, "Trust", options =>
{
    options.UseMigration = true;
    options.MigrationAssembly = "Aizen.Modules.Trust.Repository";
    options.UseLazyLoadingProxies = false;
});

builder.Services.AddAizenCache(builder.Configuration);
builder.Services.AddAizenMongo(builder.Configuration);
builder.Services.AddAizenInfoAccessor(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);

builder.Services
    .AddOptions()
    .Configure<ApplicationSettings>(builder.Configuration.GetSection(nameof(ApplicationSettings)));

builder.Services
    .AddTrustRepository(builder.Configuration)
    .AddTrustApplicationServices(builder.Configuration);

builder.Services.AddAizenErrorLocalization(builder.Configuration, typeof(Program).Assembly);

var app = builder.Build();

// Applies pending EF Core migrations at startup.
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<TrustDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.Run();
