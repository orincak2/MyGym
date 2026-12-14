using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.Server;

public sealed class ServerAccounts(SqliteDatabase database, DemoClock clock, DemoFaults faults)
{
    private static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(14);

    private const string UserFields = "u.id,u.name,u.email,u.verified,g.gym";
    private const string UserFrom = " FROM users u LEFT JOIN active_gym g ON g.user_id=u.id";

    public Task<AuthResponse> RegisterAsync(Credentials credentials, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) => StartSession(db, tx, DemoService.CreateAccount(db, tx, credentials), Provider.Email), ct);

    public Task<AuthResponse> SignInAsync(Credentials credentials, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) => StartSession(db, tx, DemoService.AuthenticateAccount(db, tx, credentials), Provider.Email), ct);

    public Task<AuthResponse> SignInDemoProviderAsync(Provider provider, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) => StartSession(db, tx, DemoService.DemoProviderAccount(db, tx, provider), provider), ct);

    public Task<Session?> IdentifyAsync(string accessToken, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) => ReadAccess(db, tx, TokenDigest(accessToken)), ct);

    public DemoService ForAccess(string accessToken)
    {
        var digest = TokenDigest(accessToken);
        return new DemoService(database, clock, faults, (db, tx) => ReadAccess(db, tx, digest));
    }

    public Task<SessionTokens> RefreshAsync(string refreshToken, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            var now = clock.GetUtcNow();
            var session = db.Rows(tx, """
                SELECT id,refresh_expires FROM api_sessions WHERE refresh_digest=$digest AND refresh_expires>$now
                """, row => (Id: row.Id(0), Expires: row.Time(1)),
                ("$digest", TokenDigest(refreshToken)), ("$now", now)).SingleOrDefault();
            Rules.Require(session.Id != Guid.Empty, ErrorCode.Unauthorized, "SignInRequired");
            var tokens = NewTokens();
            db.Run(tx, """
                UPDATE api_sessions SET access_digest=$access,access_expires=$accessExpires,refresh_digest=$refresh WHERE id=$id
                """, ("$access", TokenDigest(tokens.AccessToken)), ("$accessExpires", AccessExpiry(now, session.Expires)),
                ("$refresh", TokenDigest(tokens.RefreshToken)), ("$id", session.Id));
            return tokens;
        }, ct);

    public Task SignOutAsync(string accessToken, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            var deleted = db.Run(tx, "DELETE FROM api_sessions WHERE access_digest=$digest AND access_expires>$now",
                ("$digest", TokenDigest(accessToken)), ("$now", clock.GetUtcNow()));
            Rules.Require(deleted == 1, ErrorCode.Unauthorized, "SignInRequired");
            return deleted;
        }, ct);

    public Task<AccountAction> RequestPasswordResetAsync(string email, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            var person = DemoService.FindPerson(db, tx, DemoService.ValidateEmail(email));
            return person is null ? new("DemoReset", null) : DemoService.IssueCode(db, tx, person.Id, "reset", clock.GetUtcNow());
        }, ct);

    public Task ResetPasswordAsync(string code, string password, CancellationToken ct) =>
        database.ExecuteAsync((db, tx) =>
        {
            var user = DemoService.ChangeAccountPassword(db, tx, code, password, clock.GetUtcNow());
            return db.Run(tx, "DELETE FROM api_sessions WHERE user_id=$user", ("$user", user));
        }, ct);

    internal Guid RequireLinkActor(SqliteConnection db, SqliteTransaction tx, string accessToken)
    {
        var session = ReadAccess(db, tx, TokenDigest(accessToken)) ??
            throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
        Rules.Require(session.Verified, ErrorCode.Forbidden, "VerifyFirst");
        return session.Person.Id;
    }

    internal AuthResponse? ApplySocialIdentity(SqliteConnection db, SqliteTransaction tx, ExternalIdentity identity, Guid? linkUser)
    {
        Rules.Require(identity.Subject is { Length: > 0 and <= 255 }, ErrorCode.Validation, "ProviderAuthorizationFailed");
        var linked = db.Rows(tx, "SELECT user_id FROM auth_identities WHERE provider=$provider AND subject=$subject",
            row => row.Id(0), ("$provider", identity.Provider), ("$subject", identity.Subject)).SingleOrDefault();
        if (linkUser is { } owner)
        {
            if (linked == owner)
                return null;
            Rules.Require(linked == Guid.Empty, ErrorCode.Conflict, "ProviderIdentityInUse");
            var other = db.Count(tx, "SELECT count(*) FROM auth_identities WHERE provider=$provider AND user_id=$user",
                ("$provider", identity.Provider), ("$user", owner));
            Rules.Require(other == 0, ErrorCode.Conflict, "ProviderAlreadyLinked");
            InsertSocialIdentity(db, tx, identity, owner);
            return null;
        }

        if (linked == Guid.Empty)
        {
            if (string.IsNullOrWhiteSpace(identity.Email))
                throw new GymException(ErrorCode.Validation, "ProviderEmailRequired");
            var email = DemoService.ValidateEmail(identity.Email);
            Rules.Require(DemoService.FindPerson(db, tx, email) is null, ErrorCode.Conflict, "ProviderLinkRequired");
            linked = Guid.NewGuid();
            var name = identity.DisplayName?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 80)
                name = identity.Provider.ToString();
            DemoService.InsertUser(db, tx, linked, name, email, null, true);
            InsertSocialIdentity(db, tx, identity, linked);
        }
        return StartSession(db, tx, linked, identity.Provider);
    }

    private static void InsertSocialIdentity(SqliteConnection db, SqliteTransaction tx, ExternalIdentity identity, Guid user) =>
        db.Run(tx, "INSERT INTO auth_identities(provider,subject,user_id) VALUES($provider,$subject,$user)",
            ("$provider", identity.Provider), ("$subject", identity.Subject), ("$user", user));

    private AuthResponse StartSession(SqliteConnection db, SqliteTransaction tx, Guid user, Provider provider)
    {
        var now = clock.GetUtcNow();
        var tokens = NewTokens();
        db.Run(tx, "DELETE FROM api_sessions WHERE refresh_expires<=$now", ("$now", now));
        db.Run(tx, """
            INSERT INTO api_sessions(id,user_id,provider,access_digest,access_expires,refresh_digest,refresh_expires)
            VALUES($id,$user,$provider,$access,$accessExpires,$refresh,$refreshExpires)
            """, ("$id", Guid.NewGuid()), ("$user", user), ("$provider", provider), ("$access", TokenDigest(tokens.AccessToken)),
            ("$accessExpires", now + AccessLifetime), ("$refresh", TokenDigest(tokens.RefreshToken)),
            ("$refreshExpires", now + RefreshLifetime));
        var session = db.Rows(tx, "SELECT " + UserFields + UserFrom + " WHERE u.id=$id",
            row => SessionAt(row, provider), ("$id", user)).Single();
        return new(session, tokens);
    }

    private Session? ReadAccess(SqliteConnection db, SqliteTransaction tx, string digest) =>
        db.Rows(tx, "SELECT " + UserFields + ",s.provider" + UserFrom +
            " JOIN api_sessions s ON s.user_id=u.id WHERE s.access_digest=$digest AND s.access_expires>$now",
            row => SessionAt(row, (Provider)row.Int(5)), ("$digest", digest), ("$now", clock.GetUtcNow())).SingleOrDefault();

    private static Session SessionAt(SqliteDataReader row, Provider provider) => new(DemoService.PersonAt(row), provider, row.Bool(3), row.MaybeId(4));

    private static SessionTokens NewTokens() => new(NewToken(), NewToken());

    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static string TokenDigest(string? token) => token is { Length: 64 } && token.All(char.IsAsciiHexDigit)
        ? DemoService.Hash(token) : throw new GymException(ErrorCode.Unauthorized, "SignInRequired");

    private static DateTimeOffset AccessExpiry(DateTimeOffset now, DateTimeOffset refreshExpiry) =>
        now + AccessLifetime < refreshExpiry ? now + AccessLifetime : refreshExpiry;
}
