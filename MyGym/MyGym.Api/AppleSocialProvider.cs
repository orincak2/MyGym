using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Server;

namespace MyGym.Api;

internal sealed class AppleSocialProvider(SocialAuthSettings settings, ProviderHttp http)
{
    private const string Issuer = "https://appleid.apple.com";
    private readonly JsonWebTokenHandler _jwt = new() { MaximumTokenSizeInBytes = 24 * 1024 };

    internal async Task<ExternalIdentity> ExchangeAsync(SocialAttempt attempt, AppleAuthorization authorization, CancellationToken ct)
    {
        settings.RequireConfigured(Provider.Apple);
        var client = settings.Apple;
        using var keys = await http.JsonAsync(HttpMethod.Get, Issuer + "/auth/keys", ct);
        var validation = new TokenValidationParameters
        {
            ValidIssuer = Issuer,
            ValidAudience = client.BundleId,
            IssuerSigningKeys = new JsonWebKeySet(keys.RootElement.GetRawText()).GetSigningKeys(),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        var native = await ValidateAsync(authorization.IdentityToken, validation);
        Rules.Require(attempt.Nonce is not null && Claim(native, "nonce") == attempt.Nonce, ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
        var subject = Claim(native, "sub");
        Rules.Require(!string.IsNullOrWhiteSpace(subject), ErrorCode.Unauthorized, "ProviderAuthorizationFailed");

        using var exchanged = await http.JsonAsync(HttpMethod.Post, Issuer + "/auth/token", ct, new()
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = client.BundleId,
            ["client_secret"] = await ClientSecretAsync(client, ct),
            ["code"] = authorization.Code
        });
        var serverToken = await ValidateAsync(ProviderHttp.RequireString(exchanged.RootElement, "id_token"), validation);
        var serverNonce = Claim(serverToken, "nonce");
        Rules.Require(Claim(serverToken, "sub") == subject && (serverNonce is null || serverNonce == attempt.Nonce),
            ErrorCode.Unauthorized, "ProviderAuthorizationFailed");

        return new(Provider.Apple, subject!, VerifiedEmail(native) ?? VerifiedEmail(serverToken), authorization.DisplayName);
    }

    private async Task<JsonWebToken> ValidateAsync(string token, TokenValidationParameters validation)
    {
        var result = await _jwt.ValidateTokenAsync(token, validation);
        if (!result.IsValid || result.SecurityToken is not JsonWebToken jwt)
            throw new GymException(ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
        return jwt;
    }

    private async Task<string> ClientSecretAsync(AppleClientSettings client, CancellationToken ct)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(await File.ReadAllTextAsync(client.PrivateKeyPath, ct));
            var now = DateTime.UtcNow;
            return _jwt.CreateToken(new SecurityTokenDescriptor
            {
                Issuer = client.TeamId,
                Audience = Issuer,
                Claims = new Dictionary<string, object> { ["sub"] = client.BundleId },
                IssuedAt = now,
                Expires = now.AddMinutes(5),
                SigningCredentials = new SigningCredentials(new ECDsaSecurityKey(key) { KeyId = client.KeyId }, SecurityAlgorithms.EcdsaSha256)
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or CryptographicException)
        {
            throw new GymException(ErrorCode.NotConfigured, "ProviderNotConfigured");
        }
    }

    private static string? VerifiedEmail(JsonWebToken token) => bool.TryParse(Claim(token, "email_verified"), out var verified) && verified
        ? Claim(token, "email") : null;

    private static string? Claim(JsonWebToken token, string name) => token.TryGetClaim(name, out var claim) ? claim.Value : null;
}
