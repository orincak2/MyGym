using Microsoft.Maui.Authentication;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed class SocialSignInCoordinator(IEnumerable<ISocialSignInService> services)
{
    private readonly ISocialSignInService? _service = services.SingleOrDefault();
    private readonly SemaphoreSlim _authentication = new(1);
    private ISocialSignInService Service => _service ?? throw new GymException(ErrorCode.NotConfigured, "ProviderNotConfigured");

    internal Task<SocialProviderStatus[]> GetProvidersAsync(CancellationToken ct) => Service.GetSocialProvidersAsync(ct);

    internal async Task<bool> AuthenticateAsync(Provider provider, bool link)
    {
        if (!_authentication.Wait(0))
            return false;

        try
        {
            var verifier = SocialSignInProof.CreateVerifier();
            var start = await Service.StartSocialAsync(new(provider, SocialSignInProof.Challenge(verifier)), link);
            SocialSignInCompletion? completion;
            if (provider == Provider.Apple)
            {
#if IOS
                var authorization = await Platforms.iOS.AppleSignInPrompt.AuthenticateAsync(start.State,
                    start.Nonce ?? throw new GymException(ErrorCode.Unavailable, "InvalidServerResponse"));
                completion = authorization is null ? null : new(verifier, null, authorization);
#else
                throw new GymException(ErrorCode.NotConfigured, "ProviderNotConfigured");
#endif
            }
            else
            {
                completion = await WaitForBrowserAsync(provider, start, verifier);
            }

            if (completion is null)
                return false;
            await Service.CompleteSocialAsync(completion, link);
            return true;
        }
        finally { _authentication.Release(); }
    }

    private static async Task<SocialSignInCompletion?> WaitForBrowserAsync(Provider provider, SocialSignInStart start, string verifier)
    {
        var host = provider == Provider.Google ? "accounts.google.com" : "www.facebook.com";
        if (!Uri.TryCreate(start.AuthorizationUrl, UriKind.Absolute, out var address) ||
            address.Scheme != Uri.UriSchemeHttps || address.Host != host || !address.IsDefaultPort || address.UserInfo.Length != 0)
            throw new GymException(ErrorCode.Unavailable, "InvalidServerResponse");

        WebAuthenticatorResult result;
        try { result = await WebAuthenticator.Default.AuthenticateAsync(address, new Uri(SocialSignInProof.AppCallback)); }
        catch (OperationCanceledException) { return null; }
        if (!result.Properties.TryGetValue("state", out var state) || state != start.State)
            throw new GymException(ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
        if (result.Properties.TryGetValue("error", out var error) && error == "cancelled")
            return null;
        if (!result.Properties.TryGetValue("ticket", out var ticket) || string.IsNullOrWhiteSpace(ticket))
            throw new GymException(ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
        return new(verifier, ticket, null);
    }
}
