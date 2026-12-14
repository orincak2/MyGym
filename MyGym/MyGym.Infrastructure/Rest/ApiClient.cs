using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MyGym.Core;

namespace MyGym.Infrastructure.Rest;

public sealed class ApiClient
{
    private readonly HttpClient _http;
    private readonly ITokenStore _store;
    private readonly Uri? _endpoint;
    private readonly SemaphoreSlim _refresh = new(1);
    private (string Old, string New)? _lastRotation;

    public ApiClient(HttpClient http, ITokenStore store, Uri? endpoint, bool allowLoopbackHttp = false)
    {
        if (endpoint is not null && !SupportsEndpoint(endpoint, allowLoopbackHttp))
            throw new ArgumentException("HTTPS endpoint required", nameof(endpoint));
        _http = http;
        _store = store;
        _endpoint = endpoint;
    }

    public static bool SupportsEndpoint(Uri endpoint, bool allowLoopbackHttp) => endpoint.IsAbsoluteUri &&
        endpoint.UserInfo.Length == 0 && endpoint.Query.Length == 0 && endpoint.Fragment.Length == 0 &&
        (endpoint.Scheme == Uri.UriSchemeHttps ||
            (allowLoopbackHttp && endpoint.IsLoopback && endpoint.Scheme == Uri.UriSchemeHttp));

    internal Uri? ResolveImageAddress(string url)
    {
        if (_endpoint is null || string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(_endpoint, url, out var address) || address.UserInfo.Length != 0)
            return null;

        return address.Scheme == Uri.UriSchemeHttps ||
            (address.Scheme == Uri.UriSchemeHttp && _endpoint.Scheme == Uri.UriSchemeHttp && address.Authority == _endpoint.Authority)
            ? address : null;
    }

    internal async Task<T> SendAsync<T>(HttpMethod method, string path, string? payload, bool auth,
        Guid? operationId, int? version, CancellationToken ct, bool allowEmptyBody = false)
    {
        if (_endpoint is null)
            throw new GymException(ErrorCode.NotConfigured, "ServerNotConfigured");

        var tokens = auth ? await _store.ReadAsync(ct).ConfigureAwait(false) : null;
        if (auth && tokens is null)
            throw new GymException(ErrorCode.Unauthorized, "SignInRequired");

        var retried = false;
        var refreshed = false;
        while (true)
        {
            using var response = await SendOnceAsync(method, path, payload, tokens?.AccessToken, operationId, version, ct)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized && auth && !refreshed)
            {
                tokens = await RefreshAsync(tokens!, ct).ConfigureAwait(false);
                refreshed = true;
                continue;
            }
            if (!retried && (method == HttpMethod.Get || operationId.HasValue) &&
                (((int)response.StatusCode >= 500 && response.StatusCode != HttpStatusCode.NotImplemented) ||
                    response.StatusCode == HttpStatusCode.TooManyRequests))
            {
                var delay = Delay(response) ?? TimeSpan.FromMilliseconds(150);
                if (delay <= TimeSpan.FromSeconds(2))
                {
                    retried = true;
                    await Task.Delay(delay, ct).ConfigureAwait(false);
                    continue;
                }
            }
            if (!response.IsSuccessStatusCode)
                throw await ErrorAsync(response, ct).ConfigureAwait(false);
            if (typeof(T) == typeof(NoContent) || response.StatusCode == HttpStatusCode.NoContent)
                return default!;
            try
            {
                var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (allowEmptyBody && json.Length == 0) return default!;
                return WireJson.Read<T>(json);
            }
            catch (JsonException error)
            {
                throw new GymException(ErrorCode.Unavailable, "InvalidServerResponse", error);
            }
        }
    }

    private async Task<SessionTokens> RefreshAsync(SessionTokens stale, CancellationToken ct)
    {
        await _refresh.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var current = await _store.ReadAsync(ct).ConfigureAwait(false);
            if (current is null)
                throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
            if (current.AccessToken != stale.AccessToken)
            {
                if (_lastRotation is { } rotation && rotation.Old == stale.AccessToken && rotation.New == current.AccessToken)
                    return current;
                throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
            }
            using var response = await SendOnceAsync(HttpMethod.Post, "auth/refresh",
                WireJson.Write(new RefreshRequest(stale.RefreshToken)), null, null, null, ct).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                await _store.ClearAsync(ct).ConfigureAwait(false);
                throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
            }
            if (!response.IsSuccessStatusCode)
                throw await ErrorAsync(response, ct).ConfigureAwait(false);
            var tokens = WireJson.Read<SessionTokens>(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            if (await _store.ReadAsync(ct).ConfigureAwait(false) != current)
                throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
            await _store.WriteAsync(tokens, ct).ConfigureAwait(false);
            _lastRotation = (stale.AccessToken, tokens.AccessToken);
            return tokens;
        }
        finally { _refresh.Release(); }
    }

    private async Task<HttpResponseMessage> SendOnceAsync(HttpMethod method, string path, string? json,
        string? bearer, Guid? operationId, int? version, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(_endpoint!, path));
        if (bearer is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (operationId is { } id)
            request.Headers.Add("Idempotency-Key", id.ToString("D"));
        if (version is { } expected)
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{expected}\""));
        if (json is not null)
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        try
        {
            return await _http.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (!ct.IsCancellationRequested)
        {
            throw new GymException(operationId.HasValue ? ErrorCode.OperationPending : ErrorCode.Unavailable,
                operationId.HasValue ? "OperationPending" : "ServerTimeout", error);
        }
        catch (HttpRequestException error)
        {
            throw new GymException(operationId.HasValue ? ErrorCode.OperationPending : ErrorCode.Unavailable,
                operationId.HasValue ? "OperationPending" : "Offline", error);
        }
    }

    private static async Task<GymException> ErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        ApiError? body = null;
        try { body = WireJson.Read<ApiError>(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false)); }
        catch (JsonException) { }

        var code = response.StatusCode switch
        {
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => ErrorCode.Validation,
            HttpStatusCode.Unauthorized => ErrorCode.Unauthorized,
            HttpStatusCode.Forbidden => body?.Code == "revoked" ? ErrorCode.Revoked : ErrorCode.Forbidden,
            HttpStatusCode.NotFound => ErrorCode.NotFound,
            HttpStatusCode.Conflict when body?.Code == "capacityChanged" => ErrorCode.CapacityChanged,
            HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed => ErrorCode.Conflict,
            HttpStatusCode.TooManyRequests => ErrorCode.RateLimited,
            HttpStatusCode.NotImplemented => ErrorCode.NotConfigured,
            _ => ErrorCode.Unavailable
        };
        var message = code switch
        {
            ErrorCode.Validation => "ServerValidation",
            ErrorCode.Unauthorized => "SignInRequired",
            ErrorCode.Forbidden => "PermissionRequired",
            ErrorCode.Revoked => "CoachAccessEnded",
            ErrorCode.NotFound => "NotFound",
            ErrorCode.Conflict => "VersionConflict",
            ErrorCode.CapacityChanged => "SlotChanged",
            ErrorCode.RateLimited => "RateLimited",
            ErrorCode.NotConfigured => "ServerFeatureNotConfigured",
            _ => "ServerUnavailable"
        };
        return new GymException(code, string.IsNullOrWhiteSpace(body?.MessageKey) ? message : body.MessageKey,
            retryAfter: Delay(response));
    }

    private static TimeSpan? Delay(HttpResponseMessage response) => response.Headers.RetryAfter?.Delta ??
        (response.Headers.RetryAfter?.Date is { } until ? TimeSpan.FromMilliseconds(Math.Max(0,
            (until - DateTimeOffset.UtcNow).TotalMilliseconds)) : null);
}

internal sealed record ApiError(string? Code, string? MessageKey, string? CorrelationId);
internal sealed record RefreshRequest(string RefreshToken);
internal readonly struct NoContent;
