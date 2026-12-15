namespace Aizen.Modules.MarineIntelligence.Abstraction.Request.Consent;

public sealed record SetAiConsentRequest(bool Granted, string? ConsentTextVersion);
