using System.Security.Cryptography;
using System.Text;

namespace Aizen.Modules.ServiceRequest.Application.Common;

/// <summary>
/// marine-intelligence/05 decision 6 — the fail-closed, constant-time check backing the MI internal create
/// endpoint's caller secret. A pure function so it is unit-testable without standing up the ASP.NET host: an
/// unconfigured secret, a missing header, or a mismatch are all a plain reject — never an exception, never a
/// fallback to "open".
/// </summary>
public static class InternalCallerSecretValidator
{
    public static bool IsValid(string? providedSecret, string? configuredSecret)
    {
        if (string.IsNullOrEmpty(configuredSecret))
            return false; // unconfigured on this side → always reject, never fall open.
        if (string.IsNullOrEmpty(providedSecret))
            return false;

        var providedBytes = Encoding.UTF8.GetBytes(providedSecret);
        var configuredBytes = Encoding.UTF8.GetBytes(configuredSecret);
        if (providedBytes.Length != configuredBytes.Length)
            return false; // length mismatch is a plain reject, never an exception.

        return CryptographicOperations.FixedTimeEquals(providedBytes, configuredBytes);
    }
}
