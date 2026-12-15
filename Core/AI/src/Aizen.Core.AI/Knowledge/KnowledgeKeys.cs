using System.Text.RegularExpressions;

namespace Aizen.Core.AI.Knowledge;

internal static partial class KnowledgeKeys
{
    public static void ValidateCollection(string collection)
    {
        if (string.IsNullOrEmpty(collection) || !CollectionPattern().IsMatch(collection))
            throw new ArgumentException("Collection must be lower-case letters, digits and '-' (at most 63).", nameof(collection));
    }

    public static void ValidateSourceKey(string sourceKey)
    {
        if (string.IsNullOrWhiteSpace(sourceKey) || sourceKey.Length > 256)
            throw new ArgumentException("Source key must be 1-256 characters.", nameof(sourceKey));
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}$")]
    private static partial Regex CollectionPattern();
}
