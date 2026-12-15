using System.Numerics;
using System.Text.RegularExpressions;
using Aizen.Core.AI.Abstraction.Privacy;

namespace Aizen.Core.AI.Privacy;

/// <summary>
/// Pattern based redaction for the personal data that appears in service conversations: e-mail, Turkish and
/// international phone numbers, IBAN (mod-97 checked), Turkish national id (checksum) and payment cards (Luhn).
/// Checksums keep part and serial numbers from being removed by mistake. It is a safety net, not a guarantee:
/// names and free-text addresses are not detected.
/// </summary>
public sealed partial class RegexSensitiveDataRedactor : ISensitiveDataRedactor
{
    public RedactionResult Redact(string text)
    {
        if (string.IsNullOrEmpty(text)) return new RedactionResult(text ?? string.Empty, new Dictionary<SensitiveDataKind, int>());

        var findings = new Dictionary<SensitiveDataKind, int>();
        var result = Replace(text, Iban(), SensitiveDataKind.Iban, "[IBAN]", m => IsValidIban(m.Value));
        result = Replace(result, CardCandidate(), SensitiveDataKind.PaymentCard, "[CARD]", m => PassesLuhn(Digits(m.Value)));
        result = Replace(result, NationalIdCandidate(), SensitiveDataKind.NationalId, "[NATIONAL_ID]", m => IsValidNationalId(m.Value));
        result = Replace(result, Email(), SensitiveDataKind.Email, "[EMAIL]", _ => true);
        result = Replace(result, TurkishPhone(), SensitiveDataKind.Phone, "[PHONE]", _ => true);
        result = Replace(result, InternationalPhone(), SensitiveDataKind.Phone, "[PHONE]", _ => true);
        return new RedactionResult(result, findings);

        string Replace(string input, Regex pattern, SensitiveDataKind kind, string placeholder, Func<Match, bool> accept)
            => pattern.Replace(input, m =>
            {
                if (!accept(m)) return m.Value;
                findings[kind] = findings.GetValueOrDefault(kind) + 1;
                return placeholder;
            });
    }

    internal static bool IsValidNationalId(string value)
    {
        if (value.Length != 11 || value[0] == '0' || !value.All(char.IsAsciiDigit)) return false;
        var d = value.Select(c => c - '0').ToArray();
        var odd = d[0] + d[2] + d[4] + d[6] + d[8];
        var even = d[1] + d[3] + d[5] + d[7];
        var tenth = ((odd * 7 - even) % 10 + 10) % 10;
        return d[9] == tenth && d.Take(10).Sum() % 10 == d[10];
    }

    internal static bool PassesLuhn(string digits)
    {
        if (digits.Length is < 13 or > 19) return false;
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var n = digits[digits.Length - 1 - i] - '0';
            if (i % 2 == 1) n = n * 2 > 9 ? n * 2 - 9 : n * 2;
            sum += n;
        }

        return sum % 10 == 0;
    }

    internal static bool IsValidIban(string value)
    {
        var compact = new string(value.Where(char.IsLetterOrDigit).ToArray());
        if (compact.Length is < 15 or > 34 || compact.Count(char.IsAsciiDigit) < 10) return false;
        var rearranged = compact[4..] + compact[..4];
        var numeric = string.Concat(rearranged.Select(c => char.IsAsciiDigit(c) ? c.ToString() : (c - 'A' + 10).ToString()));
        return BigInteger.Parse(numeric) % 97 == 1;
    }

    private static string Digits(string value) => new(value.Where(char.IsAsciiDigit).ToArray());

    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(?:[ ]?[A-Z0-9]{4}){2,7}(?:[ ]?[A-Z0-9]{1,4})?\b")]
    private static partial Regex Iban();

    [GeneratedRegex(@"(?<!\d)\d(?:[ -]?\d){12,18}(?!\d)")]
    private static partial Regex CardCandidate();

    [GeneratedRegex(@"(?<!\d)[1-9]\d{10}(?!\d)")]
    private static partial Regex NationalIdCandidate();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    // Mobile numbers with or without a prefix; landlines only with a +90 or 0 prefix, so 10-digit part numbers survive.
    [GeneratedRegex(@"(?<![\d+])(?:(?:\+90|0090|0)[ -]?)?\(?5\d{2}\)?[ -]?\d{3}[ -]?\d{2}[ -]?\d{2}(?!\d)|(?<![\d+])(?:\+90|0090|0)[ -]?\(?[2-4]\d{2}\)?[ -]?\d{3}[ -]?\d{2}[ -]?\d{2}(?!\d)")]
    private static partial Regex TurkishPhone();

    [GeneratedRegex(@"(?<![\w+])\+[1-9]\d{0,2}(?:[ -]?\d{2,4}){3,5}(?!\d)")]
    private static partial Regex InternationalPhone();
}
