namespace Aizen.Core.AI.Abstraction.Privacy;

public enum SensitiveDataKind
{
    Email = 1,
    Phone = 2,
    Iban = 3,
    NationalId = 4,
    PaymentCard = 5,
}

/// <param name="Findings">How many values of each kind were replaced.</param>
public sealed record RedactionResult(string Text, IReadOnlyDictionary<SensitiveDataKind, int> Findings)
{
    public bool Changed => Findings.Count > 0;
}

/// <summary>Replaces personal data with placeholders before text leaves the platform or reaches a log.</summary>
public interface ISensitiveDataRedactor
{
    RedactionResult Redact(string text);
}
