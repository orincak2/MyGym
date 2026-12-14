using Microsoft.AspNetCore.WebUtilities;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Server;

namespace MyGym.Api;

internal static class SocialSignInEndpoints
{
    internal static void MapSocialSignIn(this RouteGroupBuilder api)
    {
        var social = api.MapGroup("/auth/social").RequireRateLimiting("accounts");
        social.MapPost("/start", (SocialSignInRequest request, SocialSignInFlow flow, CancellationToken ct) =>
            flow.StartAsync(request, null, ct));
        social.MapPost("/complete", async (SocialSignInCompletion request, SocialSignInFlow flow, CancellationToken ct) =>
            await flow.CompleteAsync(request, null, ct) ?? throw new GymException(ErrorCode.Validation, "ProviderAuthorizationFailed"));
        social.MapGet("/{provider}/callback", async (string provider, string? state, string? code, string? error,
            HttpResponse response, SocialSignInFlow flow, CancellationToken ct) =>
        {
            response.Headers["Referrer-Policy"] = "no-referrer";
            return Results.Redirect(await flow.CallbackAsync(provider, state, code, error, ct));
        });

        var link = social.MapGroup("/link").RequireAuthorization();
        link.MapGet("/providers", (SocialSignInFlow flow, RequestAccess access, CancellationToken ct) =>
            flow.ProvidersAsync(access.Token, ct));
        link.MapPost("/start", (SocialSignInRequest request, SocialSignInFlow flow, RequestAccess access, CancellationToken ct) =>
            flow.StartAsync(request, access.Token, ct));
        link.MapPost("/complete", async (SocialSignInCompletion request, SocialSignInFlow flow, RequestAccess access, CancellationToken ct) =>
        {
            await flow.CompleteAsync(request, access.Token, ct);
            return Results.NoContent();
        });
    }
}

internal sealed class SocialSignInFlow(SocialAuthSettings settings, SocialSignInStore store, BrowserSocialProvider browser, AppleSocialProvider apple)
{
    internal async Task<SocialSignInStart> StartAsync(SocialSignInRequest request, string? accessToken, CancellationToken ct)
    {
        settings.RequireConfigured(request.Provider);
        var (state, attempt) = await store.BeginAsync(request, accessToken, ct);
        return new(state, request.Provider == Provider.Apple ? null : browser.AuthorizationUrl(attempt, state), attempt.Nonce);
    }

    internal async Task<string> CallbackAsync(string providerName, string? state, string? code, string? error, CancellationToken ct)
    {
        Rules.Require(Enum.TryParse<Provider>(providerName, true, out var provider) && provider is Provider.Google or Provider.Facebook,
            ErrorCode.Validation, "InvalidProvider");
        if (state is null)
            throw new GymException(ErrorCode.Validation, "ProviderAuthorizationFailed");
        var attempt = await store.TakeBrowserAttemptAsync(provider, state, ct);
        if (error is not null || code is not { Length: > 0 and <= 4096 })
            return AppReturn(state, "error", error == "access_denied" ? "cancelled" : "failed");

        try
        {
            var identity = await browser.ExchangeAsync(attempt, code, ct);
            var ticket = await store.IssueTicketAsync(attempt, identity, ct);
            return AppReturn(state, "ticket", ticket);
        }
        catch (GymException)
        {
            return AppReturn(state, "error", "failed");
        }
    }

    internal async Task<AuthResponse?> CompleteAsync(SocialSignInCompletion request, string? accessToken, CancellationToken ct)
    {
        Rules.Require((request.Ticket is null) != (request.Apple is null), ErrorCode.Validation, "ProviderAuthorizationFailed");
        if (request.Ticket is { } ticket)
            return await store.CompleteBrowserAsync(ticket, request.Verifier, accessToken, ct);

        var authorization = request.Apple!;
        Rules.Require(authorization.Code is { Length: > 0 and <= 4096 } && authorization.IdentityToken is { Length: > 0 and <= 24576 },
            ErrorCode.Validation, "ProviderAuthorizationFailed");
        var attempt = await store.TakeAppleAttemptAsync(authorization.State, request.Verifier, accessToken, ct);
        var identity = await apple.ExchangeAsync(attempt, authorization, ct);
        return await store.CompleteAppleAsync(attempt, identity, accessToken, ct);
    }

    internal async Task<SocialProviderStatus[]> ProvidersAsync(string accessToken, CancellationToken ct)
    {
        var linked = await store.LinkedProvidersAsync(accessToken, ct);
        return Enum.GetValues<Provider>().Where(settings.IsConfigured)
            .Select(provider => new SocialProviderStatus(provider, linked.Contains(provider))).ToArray();
    }

    private static string AppReturn(string state, string key, string value) =>
        QueryHelpers.AddQueryString(SocialSignInProof.AppCallback, new Dictionary<string, string?> { ["state"] = state, [key] = value });
}
