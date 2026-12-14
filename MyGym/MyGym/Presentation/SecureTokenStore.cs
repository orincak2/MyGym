using MyGym.Core;

namespace MyGym.Presentation;

public sealed class SecureTokenStore(DataMode mode) : ITokenStore
{
    private readonly string _sessionKey = mode == DataMode.LocalApi ? "mygym.local-api.session" : "mygym.rest.session";

    public async Task<SessionTokens?> ReadAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var value = await SecureStorage.Default.GetAsync(_sessionKey);
        if (value is null) return null;
        var parts = value.Split('\n', 2);
        return parts.Length == 2 ? new(parts[0], parts[1]) : null;
    }

    public Task WriteAsync(SessionTokens tokens, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return SecureStorage.Default.SetAsync(_sessionKey, $"{tokens.AccessToken}\n{tokens.RefreshToken}");
    }

    public Task ClearAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SecureStorage.Default.Remove(_sessionKey);
        return Task.CompletedTask;
    }
}
