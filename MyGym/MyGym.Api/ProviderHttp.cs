using System.Net.Http.Headers;
using System.Text.Json;
using MyGym.Core;

namespace MyGym.Api;

internal sealed class ProviderHttp(HttpClient http) : IDisposable
{
    internal async Task<JsonDocument> JsonAsync(HttpMethod method, string url, CancellationToken ct,
        Dictionary<string, string>? form = null, string? bearer = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (form is not null)
            request.Content = new FormUrlEncodedContent(form);
        if (bearer is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new GymException(ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException ||
            error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new GymException(ErrorCode.Unavailable, "ProviderUnavailable");
        }
    }

    internal static string? ReadString(JsonElement json, string key) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    internal static string RequireString(JsonElement json, string key) => ReadString(json, key) is { Length: > 0 } value
        ? value : throw new GymException(ErrorCode.Unauthorized, "ProviderAuthorizationFailed");

    internal static bool IsTrue(JsonElement json, string key) => json.ValueKind == JsonValueKind.Object &&
        json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;

    public void Dispose() => http.Dispose();
}
