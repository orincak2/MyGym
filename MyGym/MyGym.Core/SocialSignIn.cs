using System.Security.Cryptography;
using System.Text;

namespace MyGym.Core;

public sealed record SocialSignInRequest(Provider Provider, string Challenge);
public sealed record SocialSignInStart(string State, string? AuthorizationUrl, string? Nonce);
public sealed record AppleAuthorization(string State, string Code, string IdentityToken, string? DisplayName);
public sealed record SocialSignInCompletion(string Verifier, string? Ticket, AppleAuthorization? Apple);
public sealed record SocialProviderStatus(Provider Provider, bool Linked);

public static class SocialSignInProof
{
    public const string CallbackScheme = "com.companyname.mygym.auth";
    public const string AppCallback = CallbackScheme + "://callback";

    public static string CreateVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static bool IsProof(string? value) => value is { Length: 43 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static bool Matches(string? verifier, string challenge) => IsProof(verifier) &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Challenge(verifier!)), Encoding.ASCII.GetBytes(challenge));

    public static string Base64Url(ReadOnlySpan<byte> bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
