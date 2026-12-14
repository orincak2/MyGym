using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using MyGym.Core;
using MyGym.Infrastructure.Server;

namespace MyGym.Api;

internal sealed class RequestAccess
{
    internal string? AuthenticatedToken { get; set; }
    internal string Token => AuthenticatedToken ?? throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
}

internal sealed class AccessAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, ServerAccounts accounts, RequestAccess access)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var value = Request.Headers.Authorization.ToString();
        if (value.Length == 0)
            return AuthenticateResult.NoResult();
        if (!AuthenticationHeaderValue.TryParse(value, out var header) ||
            !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) ||
            header.Parameter is not { Length: 64 } token || !token.All(char.IsAsciiHexDigit))
            return AuthenticateResult.Fail("Invalid bearer token.");

        var session = await accounts.IdentifyAsync(token, Context.RequestAborted);
        if (session is null)
            return AuthenticateResult.Fail("Invalid or expired bearer token.");

        access.AuthenticatedToken = token;
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, session.Person.Id.ToString("D"))], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer";
        return ApiProblems.Result(new GymException(ErrorCode.Unauthorized, "SignInRequired"), Context.TraceIdentifier)
            .ExecuteAsync(Context);
    }
}
