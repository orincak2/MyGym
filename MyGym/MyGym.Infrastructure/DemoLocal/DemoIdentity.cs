using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    public Task<Session?> GetSessionAsync(CancellationToken ct = default) => Read(CurrentSession, ct);

    public Task<AccountAction> RegisterAsync(Credentials credentials, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var id = CreateAccount(db, tx, credentials);
            SetSession(db, tx, id, Provider.Email);
            return IssueCode(db, tx, id, "verify", Now);
        }, ct);

    public Task<Session> SignInAsync(Credentials credentials, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var id = AuthenticateAccount(db, tx, credentials);
            SetSession(db, tx, id, Provider.Email);
            return Actor(db, tx, false);
        }, ct);

    public Task<Session> ProviderSignInAsync(Provider provider, string? credential, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var id = DemoProviderAccount(db, tx, provider);
            SetSession(db, tx, id, provider);
            return Actor(db, tx);
        }, ct);

    public Task<AccountAction> RequestVerificationAsync(CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var session = Actor(db, tx, false);
            return session.Verified ? new("AlreadyVerified", null) : IssueCode(db, tx, session.Person.Id, "verify", Now);
        }, ct);

    public Task<AccountAction> ChangeVerificationEmailAsync(string email, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var session = Actor(db, tx, false);
            Rules.Require(!session.Verified && session.Provider == Provider.Email,
                ErrorCode.Forbidden, "VerificationEmailLocked");
            var address = ValidateEmail(email);
            var assigned = FindPerson(db, tx, address);
            Rules.Require(assigned is null || assigned.Id == session.Person.Id, ErrorCode.Conflict, "EmailExists");
            db.Run(tx, "UPDATE users SET email=$email WHERE id=$user", ("$email", address), ("$user", session.Person.Id));
            db.Run(tx, "DELETE FROM auth_codes WHERE user_id=$user", ("$user", session.Person.Id));
            return IssueCode(db, tx, session.Person.Id, "verify", Now);
        }, ct);

    public Task VerifyEmailAsync(string code, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            return VerifyAccount(db, tx, Actor(db, tx, false).Person.Id, code, Now);
        }, ct);

    public Task<AccountAction> RequestPasswordResetAsync(string email, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var person = FindPerson(db, tx, ValidateEmail(email));
            return person is null ? new("DemoReset", null) : IssueCode(db, tx, person.Id, "reset", Now);
        }, ct);

    public Task ResetPasswordAsync(string code, string password, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var user = ChangeAccountPassword(db, tx, code, password, Now);
            return db.Run(tx, "DELETE FROM session WHERE user_id=$user", ("$user", user));
        }, ct);

    public Task SignOutAsync(CancellationToken ct = default) =>
        Write((db, tx) => db.Run(tx, "DELETE FROM session"), ct);

    internal static Guid CreateAccount(SqliteConnection db, SqliteTransaction tx, Credentials credentials)
    {
        var email = ValidateEmail(credentials.Email);
        var name = credentials.Name?.Trim();
        ValidatePassword(credentials.Password);
        Rules.Require(!string.IsNullOrWhiteSpace(name) && name.Length <= 80, ErrorCode.Validation, "InvalidName");
        Rules.Require(FindPerson(db, tx, email) is null, ErrorCode.Conflict, "EmailExists");
        var id = Guid.NewGuid();
        InsertUser(db, tx, id, name!, email, credentials.Password, false);
        return id;
    }

    internal static Guid DemoProviderAccount(SqliteConnection db, SqliteTransaction tx, Provider provider)
    {
        Rules.Require(provider is Provider.Apple or Provider.Facebook or Provider.Google, ErrorCode.Validation, "InvalidProvider");
        var key = provider.ToString().ToLowerInvariant();
        var id = db.Rows(tx, "SELECT user_id FROM auth_identities WHERE provider=$provider AND subject=$subject",
            row => row.Id(0), ("$provider", provider), ("$subject", key)).SingleOrDefault();
        if (id != Guid.Empty)
            return id;

        id = Guid.NewGuid();
        InsertUser(db, tx, id, $"Demo {provider}", $"demo-{key}-{id:N}@example.test", null, true);
        db.Run(tx, "INSERT INTO auth_identities VALUES($provider,$subject,$id)",
            ("$provider", provider), ("$subject", key), ("$id", id));
        return id;
    }

    internal static Guid AuthenticateAccount(SqliteConnection db, SqliteTransaction tx, Credentials credentials)
    {
        var account = db.Rows(tx, "SELECT id,salt,digest FROM users WHERE email=$email",
            row => (Id: row.Id(0), Salt: row.IsDBNull(1) ? null : row.GetFieldValue<byte[]>(1),
                Digest: row.IsDBNull(2) ? null : row.GetFieldValue<byte[]>(2)),
            ("$email", NormalizeEmail(credentials.Email))).SingleOrDefault();
        Rules.Require(credentials.Password is { Length: > 0 and <= 128 } && account is { Salt: not null, Digest: not null } &&
            CryptographicOperations.FixedTimeEquals(Digest(credentials.Password, account.Salt), account.Digest),
            ErrorCode.Unauthorized, "InvalidCredentials");
        return account.Id;
    }

    internal static int VerifyAccount(SqliteConnection db, SqliteTransaction tx, Guid user, string code, DateTimeOffset now)
    {
        var digest = CodeDigest(code);
        var matches = db.Count(tx, """
            SELECT count(*) FROM auth_codes WHERE digest=$digest AND kind='verify' AND user_id=$user AND expires>$now
            """, ("$digest", digest), ("$user", user), ("$now", now));
        Rules.Require(matches == 1, ErrorCode.Validation, "InvalidCode");
        db.Run(tx, "UPDATE users SET verified=1 WHERE id=$user", ("$user", user));
        return db.Run(tx, "DELETE FROM auth_codes WHERE user_id=$user AND kind='verify'", ("$user", user));
    }

    internal static Guid ChangeAccountPassword(SqliteConnection db, SqliteTransaction tx, string code, string password, DateTimeOffset now)
    {
        ValidatePassword(password);
        var user = db.Rows(tx, "SELECT user_id FROM auth_codes WHERE digest=$hash AND kind='reset' AND expires>$now",
            row => row.Id(0), ("$hash", CodeDigest(code)), ("$now", now)).SingleOrDefault();
        Rules.Require(user != Guid.Empty, ErrorCode.Validation, "InvalidCode");
        var salt = RandomNumberGenerator.GetBytes(16);
        db.Run(tx, "UPDATE users SET salt=$salt,digest=$digest WHERE id=$user",
            ("$salt", salt), ("$digest", Digest(password, salt)), ("$user", user));
        db.Run(tx, "DELETE FROM auth_codes WHERE user_id=$user AND kind='reset'", ("$user", user));
        return user;
    }

    internal static AccountAction IssueCode(SqliteConnection db, SqliteTransaction tx, Guid user, string kind, DateTimeOffset now)
    {
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        db.Run(tx, "DELETE FROM auth_codes WHERE user_id=$id AND kind=$kind", ("$id", user), ("$kind", kind));
        db.Run(tx, "INSERT INTO auth_codes VALUES($hash,$user,$kind,$expiry)",
            ("$hash", Hash(code)), ("$user", user), ("$kind", kind), ("$expiry", now.AddMinutes(20)));
        return new(kind == "verify" ? "DemoVerification" : "DemoReset", code);
    }

    private static void SetSession(SqliteConnection db, SqliteTransaction tx, Guid id, Provider provider) =>
        db.Run(tx, "INSERT INTO session VALUES(1,$id,$provider) ON CONFLICT(slot) DO UPDATE SET user_id=excluded.user_id,provider=excluded.provider",
            ("$id", id), ("$provider", provider));

    internal static void InsertUser(SqliteConnection db, SqliteTransaction tx, Guid id,
        string name, string email, string? password, bool verified)
    {
        var salt = password is null ? null : RandomNumberGenerator.GetBytes(16);
        db.Run(tx, "INSERT INTO users VALUES($id,$email,$name,$salt,$digest,$verified)", ("$id", id),
            ("$email", email), ("$name", name), ("$salt", salt), ("$digest", salt is null ? null : Digest(password!, salt)),
            ("$verified", verified));
    }

    private static byte[] Digest(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);

    private static string CodeDigest(string? code) => code is { Length: > 0 and <= 128 }
        ? Hash(code.Trim()) : throw new GymException(ErrorCode.Validation, "InvalidCode");

    private static string NormalizeEmail(string? email) => email?.Trim().ToLowerInvariant() ?? "";

    internal static string ValidateEmail(string? email)
    {
        var normalized = NormalizeEmail(email);
        Rules.Require(normalized.Length <= 254 && MailAddress.TryCreate(normalized, out var parsed) &&
            parsed.Address == normalized, ErrorCode.Validation, "InvalidEmail");
        return normalized;
    }

    private static void ValidatePassword(string? password) =>
        Rules.Require(password is { Length: >= 8 and <= 128 }, ErrorCode.Validation, "InvalidPassword");
}
