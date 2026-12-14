using MyGym.Application;
using MyGym.Core;

namespace MyGym.Api;

internal sealed class SocialAuthSettings
{
    public string? ApiBaseUrl { get; init; }
    public WebClientSettings Google { get; init; } = new();
    public WebClientSettings Facebook { get; init; } = new();
    public string FacebookGraphVersion { get; init; } = "v26.0";
    public AppleClientSettings Apple { get; init; } = new();

    internal bool IsConfigured(Provider provider) => provider switch
    {
        Provider.Google => BrowserBaseUri is not null && Google.IsConfigured,
        Provider.Facebook => BrowserBaseUri is not null && Facebook.IsConfigured && IsGraphVersion,
        Provider.Apple => Apple.IsConfigured,
        _ => false
    };

    internal void RequireConfigured(Provider provider) =>
        Rules.Require(IsConfigured(provider), ErrorCode.NotConfigured, "ProviderNotConfigured");

    internal WebClientSettings WebClient(Provider provider) => provider switch
    {
        Provider.Google => Google,
        Provider.Facebook => Facebook,
        _ => throw new GymException(ErrorCode.Validation, "InvalidProvider")
    };

    internal string Redirect(Provider provider)
    {
        RequireConfigured(provider);
        return new Uri(BrowserBaseUri!, $"auth/social/{provider.ToString().ToLowerInvariant()}/callback").AbsoluteUri;
    }

    private Uri? BrowserBaseUri => Uri.TryCreate(ApiBaseUrl?.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
        ? uri : null;

    private bool IsGraphVersion => FacebookGraphVersion is { Length: > 1 } && FacebookGraphVersion[0] == 'v' &&
        Version.TryParse(FacebookGraphVersion.AsSpan(1), out var version) && version.Build < 0;
}

internal sealed class WebClientSettings
{
    public string ClientId { get; init; } = "";
    public string ClientSecret { get; init; } = "";

    internal bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

internal sealed class AppleClientSettings
{
    public string BundleId { get; init; } = "";
    public string TeamId { get; init; } = "";
    public string KeyId { get; init; } = "";
    public string PrivateKeyPath { get; init; } = "";

    internal bool IsConfigured => !string.IsNullOrWhiteSpace(BundleId) && !string.IsNullOrWhiteSpace(TeamId) &&
        !string.IsNullOrWhiteSpace(KeyId) && File.Exists(PrivateKeyPath);
}
