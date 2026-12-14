using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MyGym.Api;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Server;

namespace MyGym.Infrastructure.Tests;

public sealed class SocialSignInTests
{
    [Fact]
    public async Task Google_sign_in_checks_the_handoff_proof_and_finds_the_same_user_by_subject()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = Accounts(fixture);
        var email = "google-new@example.test";
        var exchanges = 0;
        using var http = FakeHttp(async (request, token) =>
        {
            if (request.RequestUri!.Host == "oauth2.googleapis.com")
            {
                exchanges++;
                var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(token));
                Assert.Equal("https://api.example.test/v1/auth/social/google/callback", form["redirect_uri"].ToString());
                Assert.True(SocialSignInProof.IsProof(form["code_verifier"].ToString()));
                return Json("""{"access_token":"provider-google-token"}""");
            }
            Assert.Equal("openidconnect.googleapis.com", request.RequestUri.Host);
            Assert.Equal("provider-google-token", request.Headers.Authorization?.Parameter);
            return Json(JsonSerializer.Serialize(new { sub = "google-subject", email, email_verified = true, name = "Google test" }));
        });
        var flow = Flow(fixture, accounts, Settings(), http);
        var verifier = SocialSignInProof.CreateVerifier();
        var start = await flow.StartAsync(new(Provider.Google, SocialSignInProof.Challenge(verifier)), null, ct);
        var browser = QueryHelpers.ParseQuery(new Uri(start.AuthorizationUrl!).Query);
        Assert.Equal(start.State, browser["state"].ToString());
        Assert.Equal("S256", browser["code_challenge_method"].ToString());
        Assert.DoesNotContain("client_secret", browser.Keys);

        var handoff = await flow.CallbackAsync("google", start.State, "provider-code", null, ct);
        Assert.DoesNotContain("provider-code", handoff, StringComparison.Ordinal);
        await Assert.ThrowsAsync<GymException>(() => flow.CallbackAsync("google", start.State, "provider-code", null, ct));
        var completion = new SocialSignInCompletion(verifier, Ticket(handoff), null);
        await Assert.ThrowsAsync<GymException>(() => flow.CompleteAsync(completion with { Verifier = SocialSignInProof.CreateVerifier() }, null, ct));
        var account = (await flow.CompleteAsync(completion, null, ct))!;
        Assert.True(account.Session.Verified);
        Assert.Equal(email, account.Session.Person.Email);
        Assert.Equal(account.Session, await accounts.IdentifyAsync(account.Tokens.AccessToken, ct));
        await Assert.ThrowsAsync<GymException>(() => flow.CompleteAsync(completion, null, ct));

        email = "new-address@example.test";
        var next = await BrowserCompletion(flow, Provider.Google, null, ct);
        var returning = (await flow.CompleteAsync(next, null, ct))!;
        Assert.Equal(account.Session.Person, returning.Session.Person);
        Assert.Equal(2, exchanges);
    }

    [Fact]
    public async Task Facebook_requires_the_configured_app_and_links_to_an_existing_account_only_with_its_session()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = Accounts(fixture);
        var correctApp = false;
        using var http = FakeHttp((request, _) =>
        {
            Assert.Equal("graph.facebook.com", request.RequestUri!.Host);
            var response = request.RequestUri.AbsolutePath switch
            {
                "/v26.0/oauth/access_token" => Json("""{"access_token":"fb-test-token"}"""),
                "/v26.0/debug_token" => Json(JsonSerializer.Serialize(new { data = new { app_id = correctApp ? "facebook-id" : "wrong-id", is_valid = true, user_id = "fb-user" } })),
                "/v26.0/me" when correctApp => Json("""{"id":"fb-user","email":"martin@example.test","name":"Facebook test"}"""),
                _ => throw new InvalidOperationException("Unexpected Facebook request.")
            };
            return Task.FromResult(response);
        });
        var flow = Flow(fixture, accounts, Settings(), http);
        var attempt = await flow.StartAsync(new(Provider.Facebook, SocialSignInProof.Challenge(SocialSignInProof.CreateVerifier())), null, ct);
        var denied = await flow.CallbackAsync("facebook", attempt.State, "wrong-app-code", null, ct);
        Assert.Equal("failed", QueryHelpers.ParseQuery(new Uri(denied).Query)["error"].ToString());

        correctApp = true;
        var noLink = await BrowserCompletion(flow, Provider.Facebook, null, ct);
        var conflict = await Assert.ThrowsAsync<GymException>(() => flow.CompleteAsync(noLink, null, ct));
        Assert.Equal("ProviderLinkRequired", conflict.MessageKey);

        var martin = await accounts.SignInAsync(new("martin@example.test", DemoSeed.Password), ct);
        var peter = await accounts.SignInAsync(new("peter@example.test", DemoSeed.Password), ct);
        var link = await BrowserCompletion(flow, Provider.Facebook, martin.Tokens.AccessToken, ct);
        await Assert.ThrowsAsync<GymException>(() => flow.CompleteAsync(link, peter.Tokens.AccessToken, ct));
        Assert.Null(await flow.CompleteAsync(link, martin.Tokens.AccessToken, ct));
        Assert.Contains(await flow.ProvidersAsync(martin.Tokens.AccessToken, ct), item => item is { Provider: Provider.Facebook, Linked: true });

        var signIn = await BrowserCompletion(flow, Provider.Facebook, null, ct);
        var returning = (await flow.CompleteAsync(signIn, null, ct))!;
        Assert.Equal(martin.Session.Person.Id, returning.Session.Person.Id);
        Assert.Equal(Provider.Facebook, returning.Session.Provider);
    }

    [Fact]
    public async Task Apple_checks_signature_audience_and_nonce_and_exchanges_the_native_code()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = Accounts(fixture);
        using var signingKey = RSA.Create(2048);
        using var clientKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var folder = Path.GetDirectoryName(fixture.PathToDatabase)!;
        Directory.CreateDirectory(folder);
        var keyPath = Path.Combine(folder, "fixture.p8");
        await File.WriteAllTextAsync(keyPath, clientKey.ExportPkcs8PrivateKeyPem(), ct);
        var publicParameters = signingKey.ExportParameters(false);
        var jwks = JsonSerializer.Serialize(new { keys = new[] { new
        {
            kty = "RSA", alg = "RS256", kid = "apple-fixture", use = "sig",
            n = SocialSignInProof.Base64Url(publicParameters.Modulus!), e = SocialSignInProof.Base64Url(publicParameters.Exponent!)
        } } });
        var settings = Settings(keyPath);
        var exchanges = 0;
        using var http = FakeHttp(async (request, token) =>
        {
            Assert.Equal("appleid.apple.com", request.RequestUri!.Host);
            if (request.RequestUri.AbsolutePath == "/auth/keys")
                return Json(jwks);
            Assert.Equal("/auth/token", request.RequestUri.AbsolutePath);
            exchanges++;
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(token));
            Assert.Equal("native-authorization-code", form["code"].ToString());
            Assert.Equal(settings.Apple.BundleId, form["client_id"].ToString());
            Assert.DoesNotContain("redirect_uri", form.Keys);
            var secret = await new JsonWebTokenHandler().ValidateTokenAsync(form["client_secret"].ToString(), new TokenValidationParameters
            {
                ValidAudience = "https://appleid.apple.com", ValidIssuer = settings.Apple.TeamId,
                IssuerSigningKey = new ECDsaSecurityKey(clientKey) { KeyId = settings.Apple.KeyId },
                ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256]
            });
            Assert.True(secret.IsValid);
            Assert.Equal(settings.Apple.BundleId, ((JsonWebToken)secret.SecurityToken).Subject);
            return Json(JsonSerializer.Serialize(new { id_token = AppleJwt(signingKey, settings.Apple.BundleId, null) }));
        });
        var flow = Flow(fixture, accounts, settings, http);
        var verifier = SocialSignInProof.CreateVerifier();
        var request = new SocialSignInRequest(Provider.Apple, SocialSignInProof.Challenge(verifier));
        var wrongNonce = await flow.StartAsync(request, null, ct);
        var wrongAudience = await flow.StartAsync(request, null, ct);
        await Assert.ThrowsAsync<GymException>(() => flow.CompleteAsync(new(verifier, null,
            new(wrongNonce.State, "native-authorization-code", AppleJwt(signingKey, settings.Apple.BundleId, "another-nonce"), null)), null, ct));
        await Assert.ThrowsAsync<GymException>(() => flow.CompleteAsync(new(verifier, null,
            new(wrongAudience.State, "native-authorization-code", AppleJwt(signingKey, "other.bundle", wrongAudience.Nonce), null)), null, ct));
        Assert.Equal(0, exchanges);

        var start = await flow.StartAsync(request, null, ct);
        var completion = new SocialSignInCompletion(verifier, null,
            new(start.State, "native-authorization-code", AppleJwt(signingKey, settings.Apple.BundleId, start.Nonce), "Apple test"));
        var account = (await flow.CompleteAsync(completion, null, ct))!;
        Assert.Equal(Provider.Apple, account.Session.Provider);
        Assert.Equal("apple-fixture@example.test", account.Session.Person.Email);
        Assert.True(account.Session.Verified);
        Assert.Equal(1, exchanges);
        await Assert.ThrowsAsync<GymException>(() => flow.CompleteAsync(completion, null, ct));
    }

    private static async Task<SocialSignInCompletion> BrowserCompletion(SocialSignInFlow flow, Provider provider, string? accessToken, CancellationToken ct)
    {
        var verifier = SocialSignInProof.CreateVerifier();
        var start = await flow.StartAsync(new(provider, SocialSignInProof.Challenge(verifier)), accessToken, ct);
        var handoff = await flow.CallbackAsync(provider.ToString().ToLowerInvariant(), start.State, "provider-code", null, ct);
        return new(verifier, Ticket(handoff), null);
    }

    private static string Ticket(string handoff) => QueryHelpers.ParseQuery(new Uri(handoff).Query)["ticket"].ToString();

    private static string AppleJwt(RSA key, string audience, string? nonce)
    {
        var claims = new Dictionary<string, object> { ["sub"] = "apple-user", ["email"] = "apple-fixture@example.test", ["email_verified"] = "true" };
        if (nonce is not null)
            claims["nonce"] = nonce;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "https://appleid.apple.com", Audience = audience, Claims = claims,
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(key) { KeyId = "apple-fixture" }, SecurityAlgorithms.RsaSha256)
        });
    }

    private static SocialAuthSettings Settings(string keyPath = "") => new()
    {
        ApiBaseUrl = "https://api.example.test/v1/",
        Google = new() { ClientId = "google-id", ClientSecret = "google-secret-fixture" },
        Facebook = new() { ClientId = "facebook-id", ClientSecret = "facebook-secret-fixture" },
        Apple = new() { BundleId = "sk.mygym.fixture", TeamId = "TEAMFIXTURE", KeyId = "fixture-key", PrivateKeyPath = keyPath }
    };

    private static ServerAccounts Accounts(DemoFixture fixture) => new(fixture.Database, fixture.Clock, fixture.Faults);

    private static SocialSignInFlow Flow(DemoFixture fixture, ServerAccounts accounts, SocialAuthSettings settings, ProviderHttp http) =>
        new(settings, new SocialSignInStore(fixture.Database, accounts, fixture.Clock),
            new BrowserSocialProvider(settings, http), new AppleSocialProvider(settings, http));

    private static ProviderHttp FakeHttp(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new HttpClient(new Handler(send)));

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
        { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
