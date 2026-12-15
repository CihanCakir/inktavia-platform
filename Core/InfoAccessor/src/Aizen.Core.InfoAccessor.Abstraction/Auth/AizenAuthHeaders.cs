namespace Aizen.Core.InfoAccessor.Abstraction;

/// <summary>
/// Well-known auth-related HTTP headers exchanged between BFFs and internal module APIs.
/// </summary>
public static class AizenAuthHeaders
{
    /// <summary>
    /// Shared secret proving the caller is a trusted BFF. When it matches
    /// <c>BffAssertion:SharedSecret</c>, the module honors the asserted identity headers below.
    /// </summary>
    public const string BffAssertion = "X-Aizen-Bff-Assertion";

    /// <summary>BFF-asserted Identity user id (numeric). Honored only with a valid <see cref="BffAssertion"/>.</summary>
    public const string AssertedUserId = "X-Aizen-User-Id";

    /// <summary>BFF-asserted provider (Organizer) profile id. Optional.</summary>
    public const string AssertedProfileId = "X-Aizen-Provider-Profile-Id";

    /// <summary>
    /// Shared secret proving the caller is a trusted internal module (not a BFF, not an end user) — used by
    /// write endpoints a background job calls with no end-user JWT to forward (marine-intelligence/05 decision
    /// 6). Deliberately separate from <see cref="BffAssertion"/>: this never carries or implies a user identity
    /// — the caller passes the acting owner id explicitly in its own request body. Never logged, never put in
    /// an exception message, and excluded from OpenTelemetry HTTP header capture on both sides.
    /// </summary>
    public const string InternalCallerSecret = "X-Aizen-Internal-Secret";
}
