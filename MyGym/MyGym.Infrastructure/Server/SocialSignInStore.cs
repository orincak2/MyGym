using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.Server;

public sealed record ExternalIdentity(Provider Provider, string Subject, string? Email, string? DisplayName);

public sealed record SocialAttempt(Provider Provider, string Challenge, Guid? LinkUser, string? ProviderVerifier,
    string? Nonce, DateTimeOffset Expires);

public sealed class SocialSignInStore(SqliteDatabase database, ServerAccounts accounts, DemoClock clock)
{
    public Task<(string State, SocialAttempt Attempt)> BeginAsync(SocialSignInRequest request, string? accessToken, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            Rules.Require(request.Provider is Provider.Google or Provider.Facebook or Provider.Apple &&
                SocialSignInProof.IsProof(request.Challenge), ErrorCode.Validation, "ProviderAuthorizationFailed");
            var owner = accessToken is null ? (Guid?)null : accounts.RequireLinkActor(db, tx, accessToken);
            var now = clock.GetUtcNow();
            db.Run(tx, "DELETE FROM social_sign_in_attempts WHERE expires<=$now", ("$now", now));
            db.Run(tx, "DELETE FROM social_sign_in_tickets WHERE expires<=$now", ("$now", now));
            var state = NewSecret();
            var attempt = new SocialAttempt(request.Provider, request.Challenge, owner,
                request.Provider == Provider.Google ? SocialSignInProof.CreateVerifier() : null,
                request.Provider == Provider.Apple ? NewSecret() : null, now.AddMinutes(10));
            db.Run(tx, """
                INSERT INTO social_sign_in_attempts(digest,provider,challenge,link_user,provider_verifier,nonce,expires)
                VALUES($digest,$provider,$challenge,$owner,$verifier,$nonce,$expires)
                """, ("$digest", Digest(state)), ("$provider", attempt.Provider), ("$challenge", attempt.Challenge),
                ("$owner", attempt.LinkUser), ("$verifier", attempt.ProviderVerifier), ("$nonce", attempt.Nonce), ("$expires", attempt.Expires));
            return (state, attempt);
        }, ct);

    public Task<SocialAttempt> TakeBrowserAttemptAsync(Provider provider, string state, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) => TakeAttempt(db, tx, state, provider, null, null), ct);

    public Task<SocialAttempt> TakeAppleAttemptAsync(string state, string verifier, string? accessToken, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) => TakeAttempt(db, tx, state, Provider.Apple, verifier, accessToken), ct);

    public Task<string> IssueTicketAsync(SocialAttempt attempt, ExternalIdentity identity, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            var now = clock.GetUtcNow();
            Rules.Require(attempt.Expires > now && attempt.Provider == identity.Provider, ErrorCode.Validation, "ProviderAuthorizationFailed");
            var ticket = NewSecret();
            db.Run(tx, """
                INSERT INTO social_sign_in_tickets(digest,provider,challenge,link_user,subject,email,display_name,expires)
                VALUES($digest,$provider,$challenge,$owner,$subject,$email,$name,$expires)
                """, ("$digest", Digest(ticket)), ("$provider", attempt.Provider), ("$challenge", attempt.Challenge),
                ("$owner", attempt.LinkUser), ("$subject", identity.Subject), ("$email", identity.Email),
                ("$name", identity.DisplayName), ("$expires", now.AddMinutes(2)));
            return ticket;
        }, ct);

    public Task<AuthResponse?> CompleteBrowserAsync(string ticket, string verifier, string? accessToken, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            var digest = Digest(ticket);
            var stored = db.Rows(tx, """
                SELECT provider,challenge,link_user,subject,email,display_name
                FROM social_sign_in_tickets WHERE digest=$digest AND expires>$now
                """, row => (Identity: new ExternalIdentity((Provider)row.Int(0), row.Text(3), row.MaybeText(4), row.MaybeText(5)),
                    Challenge: row.Text(1), Owner: row.MaybeId(2)),
                ("$digest", digest), ("$now", clock.GetUtcNow())).SingleOrDefault();
            Rules.Require(stored.Identity is not null && SocialSignInProof.Matches(verifier, stored.Challenge),
                ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
            RequireOwner(db, tx, stored.Owner, accessToken);
            var result = accounts.ApplySocialIdentity(db, tx, stored.Identity!, stored.Owner);
            db.Run(tx, "DELETE FROM social_sign_in_tickets WHERE digest=$digest", ("$digest", digest));
            return result;
        }, ct);

    public Task<AuthResponse?> CompleteAppleAsync(SocialAttempt attempt, ExternalIdentity identity, string? accessToken, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            Rules.Require(attempt.Provider == Provider.Apple && identity.Provider == Provider.Apple &&
                attempt.Expires > clock.GetUtcNow(), ErrorCode.Validation, "ProviderAuthorizationFailed");
            RequireOwner(db, tx, attempt.LinkUser, accessToken);
            return accounts.ApplySocialIdentity(db, tx, identity, attempt.LinkUser);
        }, ct);

    public Task<Provider[]> LinkedProvidersAsync(string accessToken, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            var owner = accounts.RequireLinkActor(db, tx, accessToken);
            return db.Rows(tx, "SELECT provider FROM auth_identities WHERE user_id=$id ORDER BY provider",
                row => (Provider)row.Int(0), ("$id", owner));
        }, ct);

    private SocialAttempt TakeAttempt(SqliteConnection db, SqliteTransaction tx, string state, Provider provider,
        string? verifier, string? accessToken)
    {
        var digest = Digest(state);
        var attempt = db.Rows(tx, """
            SELECT provider,challenge,link_user,provider_verifier,nonce,expires
            FROM social_sign_in_attempts WHERE digest=$digest AND provider=$provider AND expires>$now
            """, row => new SocialAttempt((Provider)row.Int(0), row.Text(1), row.MaybeId(2), row.MaybeText(3), row.MaybeText(4), row.Time(5)),
            ("$digest", digest), ("$provider", provider), ("$now", clock.GetUtcNow())).SingleOrDefault()
            ?? throw new GymException(ErrorCode.Validation, "ProviderAuthorizationFailed");
        if (provider == Provider.Apple)
        {
            Rules.Require(SocialSignInProof.Matches(verifier, attempt.Challenge), ErrorCode.Unauthorized, "ProviderAuthorizationFailed");
            RequireOwner(db, tx, attempt.LinkUser, accessToken);
        }
        db.Run(tx, "DELETE FROM social_sign_in_attempts WHERE digest=$digest", ("$digest", digest));
        return attempt;
    }

    private void RequireOwner(SqliteConnection db, SqliteTransaction tx, Guid? owner, string? accessToken)
    {
        var actor = accessToken is null ? (Guid?)null : accounts.RequireLinkActor(db, tx, accessToken);
        Rules.Require(actor == owner, ErrorCode.Forbidden, "ProviderAuthorizationFailed");
    }

    private static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static string Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit)
        ? DemoService.Hash(value) : throw new GymException(ErrorCode.Validation, "ProviderAuthorizationFailed");
}
