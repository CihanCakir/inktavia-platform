using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

/// <summary>Minimal <see cref="IOptionsMonitor{TOptions}"/> over a fixed, mutable value — tests change
/// <see cref="CurrentValue"/> directly; nothing here ever raises <see cref="OnChange"/>.</summary>
public sealed class StaticOptionsMonitor<T> : IOptionsMonitor<T>
{
    public StaticOptionsMonitor(T value) => CurrentValue = value;

    public T CurrentValue { get; set; }
    public T Get(string? name) => CurrentValue;
    public IDisposable? OnChange(Action<T, string?> listener) => null;
}
