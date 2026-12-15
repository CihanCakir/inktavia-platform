using Aizen.Modules.MarineIntelligence.Application.Assessment;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

public sealed class FakeServiceCategoryCatalog : IServiceCategoryCatalog
{
    public HashSet<string> Codes { get; } = new(StringComparer.OrdinalIgnoreCase) { "ENGINE_MAINTENANCE", "ANTIFOULING" };

    public Task<IReadOnlySet<string>> GetValidCodesAsync(CancellationToken ct) => Task.FromResult((IReadOnlySet<string>)Codes);
}
