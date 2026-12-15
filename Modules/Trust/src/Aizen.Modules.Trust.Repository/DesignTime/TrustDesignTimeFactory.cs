using System;
using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Aizen.Modules.Trust.Repository.Persistence;

namespace Aizen.Modules.Trust.Repository.DesignTime;

public class TrustDesignTimeFactory : IDesignTimeDbContextFactory<TrustDbContext>
{
    private const string STARTUP_PROJECT_NAME = "Aizen.Modules.Trust";
    private const string DB_NAME = "Trust";

    public TrustDbContext CreateDbContext(string[] args)
    {
        var configuration = BuildConfiguration();
        var cs = ResolveConnectionString(configuration, DB_NAME);

        var opts = new DbContextOptionsBuilder<TrustDbContext>()
            .UseNpgsql(cs, b => b.MigrationsAssembly("Aizen.Modules.Trust.Repository"))
            .Options;

        return new TrustDbContext(opts);
    }

    private static IConfiguration BuildConfiguration()
    {
        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Local";
        var basePath = ProbeStartupPath();

        var builder = new ConfigurationBuilder()
            .SetBasePath(basePath)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile($"appsettings.{env}.json", optional: true)
            .AddEnvironmentVariables();

        return builder.Build();
    }

    private static string ProbeStartupPath()
    {
        var current = Directory.GetCurrentDirectory();

        var candidate = Path.GetFullPath(Path.Combine(current, "..", STARTUP_PROJECT_NAME, "configuration"));
        if (File.Exists(Path.Combine(candidate, "appsettings.json")))
            return candidate;

        candidate = Path.GetFullPath(Path.Combine(current, "..", "..", STARTUP_PROJECT_NAME, "configuration"));
        if (File.Exists(Path.Combine(candidate, "appsettings.json")))
            return candidate;

        candidate = Path.GetFullPath(Path.Combine(current, "configuration"));
        if (File.Exists(Path.Combine(candidate, "appsettings.json")))
            return candidate;

        throw new InvalidOperationException(
            $"appsettings.json was not found. Check the '{STARTUP_PROJECT_NAME}/configuration' folder.");
    }

    private static string ResolveConnectionString(IConfiguration configuration, string name)
    {
        var fromDatabaseSettings = configuration.GetSection("DatabaseSettings")?
            .GetSection(name)?["ConnectionString"];

        var fromConnectionStrings = configuration.GetConnectionString(name);

        var cs = fromDatabaseSettings ?? fromConnectionStrings;
        if (string.IsNullOrWhiteSpace(cs))
            throw new InvalidOperationException(
                $"Connection string was not found. Define `DatabaseSettings:{name}:ConnectionString`.");

        return cs;
    }
}
