using System.Net;
using System.Text.Json;
using Refit;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>
/// Translates a non-success <c>Refit.ApiResponse&lt;T&gt;</c> from the MI owner surface into a
/// <see cref="MobileAiAssessmentException"/>, passing the module's own <c>{code,message}</c> body through
/// verbatim on 409 (decision/scope: "module 409s passed through") rather than hardcoding a second copy of the
/// module's own result codes in the BFF.
/// </summary>
internal static class MiRemoteErrorReader
{
    public static void ThrowIfError(IApiResponse response, string notFoundCode, string notFoundMessage)
    {
        if (response.IsSuccessStatusCode) return;

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new MobileAiAssessmentException(404, notFoundCode, notFoundMessage);

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var (code, message) = ReadCodeAndMessage(response);
            throw new MobileAiAssessmentException(409, code, message);
        }

        throw new Aizen.Core.Infrastructure.Exception.AizenUpstreamException(
            Guid.NewGuid().ToString(), (int)response.StatusCode);
    }

    private static (string Code, string Message) ReadCodeAndMessage(IApiResponse response)
    {
        var raw = response.Error?.Content;
        if (string.IsNullOrWhiteSpace(raw))
            return ("invalid-state", "The assessment is not in a state that allows this action.");

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var code = doc.RootElement.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String
                ? c.GetString() ?? "invalid-state"
                : "invalid-state";
            var message = doc.RootElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString() ?? "The assessment is not in a state that allows this action."
                : "The assessment is not in a state that allows this action.";
            return (code, message);
        }
        catch (JsonException)
        {
            return ("invalid-state", "The assessment is not in a state that allows this action.");
        }
    }
}
