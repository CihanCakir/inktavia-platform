using Aizen.Core.IOC;
using Aizen.Core.IOC.Abstraction.Service;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Core.Starter.Abstraction.UnitTests;

public class ServiceResolutionTests
{
    public interface IProbe : IAizenServiceScope
    {
        Task<Guid> GetIdAsync();
    }

    public sealed class Probe : IProbe
    {
        private readonly Guid _id = Guid.NewGuid();
        public Task<Guid> GetIdAsync() => Task.FromResult(_id);
    }

    public static IServiceProvider Build()
    {
        var factory = new AizenServiceProviderFactory();
        var services = new ServiceCollection();
        services.AddScoped<IProbe, Probe>();
        services.AddScoped<Probe>();
        services.AddSingleton<IComparable>("same");
        return factory.CreateServiceProvider(factory.CreateBuilder(services));
    }

    [Fact]
    public async Task ResolutionUsesOneTypedProxyAndKeepsScopesIndependent()
    {
        var root = Build();
        using var lifetime = (IDisposable)root;
        using var first = root.CreateScope();
        using var second = root.CreateScope();
        var a = first.ServiceProvider.GetRequiredService<IProbe>();
        var b = second.ServiceProvider.GetRequiredService<IProbe>();
        Assert.Same(first.ServiceProvider.GetRequiredService<IComparable>(),
                    second.ServiceProvider.GetRequiredService<IComparable>());
        Assert.IsType<Probe>(first.ServiceProvider.GetRequiredService<Probe>());
        Assert.IsAssignableFrom<AizenServiceDecorator<IProbe>>(a);
        Assert.Same(a, first.ServiceProvider.GetRequiredService<IProbe>());
        Assert.NotEqual(await a.GetIdAsync(), await b.GetIdAsync());
    }
}
