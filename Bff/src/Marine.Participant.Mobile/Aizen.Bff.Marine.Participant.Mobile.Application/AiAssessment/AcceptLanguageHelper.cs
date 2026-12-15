namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>bff-marine-mobile/01 decision 8 — pure header parsing, shared by the start handler (explicit
/// language wins, else this) and every read/re-fetch handler (decision 7's category-name language).</summary>
public static class AcceptLanguageHelper
{
    private static readonly string[] Supported = { "tr", "en", "ar" };

    /// <summary>First tag (in header order) whose primary subtag is tr/en/ar; null if none match or the header
    /// is absent.</summary>
    public static string? ResolvePreferred(string? acceptLanguageHeader)
    {
        if (string.IsNullOrWhiteSpace(acceptLanguageHeader)) return null;

        foreach (var part in acceptLanguageHeader.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var primary = part.Split(';')[0].Trim().ToLowerInvariant().Split('-')[0];
            if (Array.IndexOf(Supported, primary) >= 0) return primary;
        }

        return null;
    }
}
