using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>
/// SHA-256 of the arguments JSON with every object's keys sorted, so the same arguments in a different key
/// order hash identically. Falls back to hashing the raw bytes when the input is not valid JSON — hashing must
/// never throw, since the gateway hashes even rejected (invalid) arguments for the audit row.
/// </summary>
public static class CanonicalJsonHasher
{
    public static string ComputeHash(string json)
    {
        byte[] canonicalBytes;
        try
        {
            using var document = JsonDocument.Parse(json);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                WriteCanonical(writer, document.RootElement);
            }
            canonicalBytes = stream.ToArray();
        }
        catch (JsonException)
        {
            canonicalBytes = Encoding.UTF8.GetBytes(json);
        }

        return Convert.ToHexString(SHA256.HashData(canonicalBytes)).ToLowerInvariant();
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                    WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }
}
