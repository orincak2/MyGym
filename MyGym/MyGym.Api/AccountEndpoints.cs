using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Server;

namespace MyGym.Api;

internal static class AccountEndpoints
{
    internal static void MapAccounts(this RouteGroupBuilder api, bool development)
    {
        var auth = api.MapGroup("/auth").RequireRateLimiting("accounts");
        auth.MapPost("/register", async (Credentials credentials, ServerAccounts accounts, CancellationToken ct) =>
        {
            RequireDevelopment(development, "EmailDeliveryNotConfigured");
            return Results.Ok(await accounts.RegisterAsync(credentials, ct));
        });
        auth.MapPost("/login", (Credentials credentials, ServerAccounts accounts, CancellationToken ct) =>
            accounts.SignInAsync(credentials, ct));
        auth.MapPost("/refresh", (RefreshBody body, ServerAccounts accounts, CancellationToken ct) =>
            accounts.RefreshAsync(body.RefreshToken, ct));
        auth.MapPost("/provider", (ProviderBody body, ServerAccounts accounts, CancellationToken ct) =>
        {
            RequireDevelopment(development && body.Credential == "mygym-local-demo", "ProviderNotConfigured");
            Rules.Require(Enum.TryParse<Provider>(body.Provider, true, out var provider), ErrorCode.Validation, "InvalidProvider");
            return accounts.SignInDemoProviderAsync(provider, ct);
        });

        auth.MapPost("/password-reset", (ResetBody body, ServerAccounts accounts, CancellationToken ct) =>
        {
            RequireDevelopment(development, "EmailDeliveryNotConfigured");
            return accounts.RequestPasswordResetAsync(body.Email, ct);
        });
        auth.MapPost("/confirm-password-reset", async (NewPasswordBody body, ServerAccounts accounts, CancellationToken ct) =>
        {
            RequireDevelopment(development, "EmailDeliveryNotConfigured");
            await accounts.ResetPasswordAsync(body.Code, body.Password, ct);
            return Results.NoContent();
        });

        var protectedAuth = auth.MapGroup("").RequireAuthorization();
        protectedAuth.MapPost("/logout", async (RequestAccess access, ServerAccounts accounts, CancellationToken ct) =>
        {
            await accounts.SignOutAsync(access.Token, ct);
            return Results.NoContent();
        });
        protectedAuth.MapPost("/send-verification", (DemoService data, CancellationToken ct) =>
        {
            RequireDevelopment(development, "EmailDeliveryNotConfigured");
            return data.RequestVerificationAsync(ct);
        });
        protectedAuth.MapPost("/change-verification-email", (EmailBody body, DemoService data, CancellationToken ct) =>
        {
            RequireDevelopment(development, "EmailDeliveryNotConfigured");
            return data.ChangeVerificationEmailAsync(body.Email, ct);
        });
        protectedAuth.MapPost("/verify-email", async (VerifyBody body, DemoService data, CancellationToken ct) =>
        {
            RequireDevelopment(development, "EmailDeliveryNotConfigured");
            await data.VerifyEmailAsync(body.Code, ct);
            return Results.NoContent();
        });
        api.MapGet("/me", async (DemoService data, CancellationToken ct) =>
            await data.GetSessionAsync(ct) ?? throw new GymException(ErrorCode.Unauthorized, "SignInRequired"))
            .RequireAuthorization();
    }

    private static void RequireDevelopment(bool supported, string message) =>
        Rules.Require(supported, ErrorCode.NotConfigured, message);

    private sealed record RefreshBody(string RefreshToken);
    private sealed record ProviderBody(string Provider, string Credential);
    private sealed record EmailBody(string Email);
    private sealed record ResetBody(string Email);
    private sealed record NewPasswordBody(string Code, string Password);
    private sealed record VerifyBody(string Code);
}
