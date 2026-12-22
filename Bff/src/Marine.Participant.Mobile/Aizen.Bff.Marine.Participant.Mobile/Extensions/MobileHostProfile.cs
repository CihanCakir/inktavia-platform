using Aizen.Core.InfoAccessor.Abstraction;

namespace Aizen.Bff.Marine.Participant.Mobile.Extensions;

public static class MobileHostProfile
{
    public static AizenAppInfo Create(string? qaHttpOnly) => new()
    {
        Name = "MarineMobileBff",
        Type = AppType.Bff,
        // A QA HTTP replica has no connected owners. Consuming the shared queue here
        // would take realtime events away from the regular notification hub.
        TypeInclude = qaHttpOnly == "1" ? [] : [AppType.Worker]
    };
}
