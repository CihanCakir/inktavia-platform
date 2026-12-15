using System.Globalization;
using System.Text;

namespace Aizen.Core.AI.Text;

/// <summary>
/// Folds text for keyword search so Turkish and English match the way people type: case and diacritics are
/// removed ("Yağ değişimi", "YAĞ DEĞİŞİMİ" and "yag degisimi" become the same tokens), and the Turkish dotted and
/// dotless i both become "i". The same folding must be applied when indexing and when querying.
/// </summary>
public static class SearchTextNormalizer
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        // Turkish
        "ve", "ile", "bir", "bu", "su", "o", "da", "de", "mi", "mu", "ne", "icin", "gibi", "daha", "cok", "ya",
        "veya", "ama", "ki", "her", "olan", "olarak", "nasil", "neden",
        // English
        "a", "an", "the", "and", "or", "of", "to", "in", "on", "for", "is", "are", "be", "with", "by", "it", "as",
        "at", "how", "what", "why",
    };

    public static string Normalize(string? text) => string.Join(' ', Tokenize(text));

    public static IReadOnlyList<string> Tokenize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();

        var folded = Fold(text);
        var tokens = new List<string>();
        var current = new StringBuilder();

        foreach (var ch in folded)
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
                continue;
            }

            Flush();
        }

        Flush();
        return tokens;

        void Flush()
        {
            if (current.Length == 0) return;
            var token = current.ToString();
            current.Clear();
            if (!StopWords.Contains(token)) tokens.Add(token);
        }
    }

    private static string Fold(string text)
    {
        var mapped = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            mapped.Append(ch switch
            {
                'İ' or 'I' or 'ı' => 'i',
                _ => ch,
            });
        }

        var decomposed = mapped.ToString().Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                result.Append(char.ToLowerInvariant(ch));
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }
}
