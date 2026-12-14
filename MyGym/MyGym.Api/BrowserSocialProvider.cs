using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Server;

namespace MyGym.Api;

internal sealed class BrowserSocialProvider(SocialAuthSettings settings, ProviderHttp http)
{
    internal string AuthorizationUrl(SocialAttempt attempt, string state)
    {
        var provider = attempt.Provider;
        var client = settings.WebClient(provider);
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = client.ClientId,
            ["redirect_uri"] = settings.Redirect(provider),
            ["response_type"] = "code",
            ["state"] = state
        };
        if (provider == Provider.Google)
        {
            query["scope"] = "openid email profile";
            query["code_challenge"] = SocialSignInProof.Challenge(attempt.ProviderVerifier!);
            query["code_challenge_method"] = "S256";
            return QueryHelpers.AddQueryString("https://accounts.google.com/o/oauth2/v2/auth", query);
        }

        query["scope"] = "email,public_profile";
        return QueryHelpers.AddQueryString($"https://www.facebook.com/{settings.FacebookGraphVersion}/dialog/oauth", query);
    }

    internal async Task<ExternalIdentity> ExchangeAsync(SocialAttempt attempt, string code, CancellationToken ct)
    {
        var client = settings.WebClient(attempt.Provider);
        var fields = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["client_id"] = client.ClientId,
            ["client_secret"] = client.ClientSecret,
            ["redirect_uri"] = settings.Redirect(attempt.Provider)
        };

        if (attempt.Provider == Provider.Google)
        {
            fields["code_verifier"] = attempt.ProviderVerifier!;
            using var tokens = await http.JsonAsync(HttpMethod.Post, "https://oauth2.googleapis.com/token", ct, fields);
            using var user = await http.JsonAsync(HttpMethod.Get, "https://openidconnect.googleapis.com/v1/userinfo", ct,
                bearer: ProviderHttp.RequireString(tokens.RootElement, "access_token"));
            var profile = user.RootElement;
            return new(Provider.Google, ProviderHttp.RequireString(profile, "sub"),
                ProviderHttp.IsTrue(profile, "email_verified") ? ProviderHttp.ReadString(profile, "email") : null,
                ProviderHttp.ReadString(profile, "name"));
        }

        var graph = $"https://graph.facebook.com/{settings.FacebookGraphVersion}/";
        using var facebookTokens = await http.JsonAsync(HttpMethod.Post, graph + "oauth/access_token", ct, fields);
        var accessToken = ProviderHttp.RequireString(facebookTokens.RootElement, "access_token");
        using var debug = await http.JsonAsync(HttpMethod.Get, QueryHelpers.AddQueryString(graph + "debug_token", "input_token", accessToken), ct,
            bearer: $"{client.ClientId}|{client.ClientSecret}");
        Rules.Require(debug.RootElement.TryGetProperty("data", out var tokenInfo) && ProviderHttp.IsTrue(tokenInfo, "is_valid") &&
            ProviderHttp.ReadString(tokenInfo, "app_id") == client.ClientId, ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
        var subject = ProviderHttp.RequireString(tokenInfo, "user_id");
        var proof = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(client.ClientSecret), Encoding.UTF8.GetBytes(accessToken)));
        using var person = await http.JsonAsync(HttpMethod.Get, QueryHelpers.AddQueryString(graph + "me",
            new Dictionary<string, string?> { ["fields"] = "id,name,email", ["appsecret_proof"] = proof }), ct, bearer: accessToken);
        var facebook = person.RootElement;
        Rules.Require(ProviderHttp.RequireString(facebook, "id") == subject, ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
        return new(Provider.Facebook, subject, ProviderHttp.ReadString(facebook, "email"), ProviderHttp.ReadString(facebook, "name"));
    }
}
