using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed class DemoClock : TimeProvider
{
    private long _offset;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref _offset));
    public void Advance(TimeSpan duration) => Interlocked.Add(ref _offset, duration.Ticks);
    internal void Reset() => Interlocked.Exchange(ref _offset, 0);
}

public sealed class DemoFaults
{
    private int _fault;
    internal bool Consume(DemoFault fault) =>
        Interlocked.CompareExchange(ref _fault, (int)DemoFault.None, (int)fault) == (int)fault;
    public void Set(DemoFault fault) => Interlocked.Exchange(ref _fault, (int)fault);
}

public sealed partial class DemoService(SqliteDatabase database, DemoClock time, DemoFaults faults) :
    IIdentityService, IGymContextService, IMembershipService, IVisitService, IBookingService, ICatalogService,
    ICatalogAdminService, IPlanService, IWorkoutService, ICoachingService, IDelegatedGymService,
    INotificationService, IDemoTools
{
    private readonly Func<SqliteConnection, SqliteTransaction, Session?>? _readServerSession;

    internal DemoService(SqliteDatabase database, DemoClock time, DemoFaults faults,
        Func<SqliteConnection, SqliteTransaction, Session?> readServerSession) : this(database, time, faults)
    {
        _readServerSession = readServerSession;
    }

    private DateTimeOffset Now => time.GetUtcNow();

    private Task<T> Read<T>(Func<SqliteConnection, SqliteTransaction, T> read, CancellationToken ct)
    {
        Online();
        return database.ExecuteAsync(read, ct);
    }

    private async Task<T> Write<T>(Func<SqliteConnection, SqliteTransaction, T> write, CancellationToken ct)
    {
        Online();
        var result = await database.ExecuteAsync((db, tx) =>
        {
            var value = write(db, tx);
            if (faults.Consume(DemoFault.StorageFailure))
                throw new GymException(ErrorCode.StorageFailure, "StorageFailure");
            return value;
        }, ct).ConfigureAwait(false);
        if (faults.Consume(DemoFault.TimeoutAfterCommit))
            throw new GymException(ErrorCode.OperationPending, "OperationPending");
        return result;
    }

    private void Online()
    {
        if (faults.Consume(DemoFault.Offline))
            throw new GymException(ErrorCode.Unavailable, "Offline");
    }

    private static Session? LocalSession(SqliteConnection db, SqliteTransaction tx) =>
        db.Rows(tx, """
            SELECT u.id,u.name,u.email,u.verified,s.provider,g.gym FROM session s JOIN users u ON u.id=s.user_id
            LEFT JOIN active_gym g ON g.user_id=u.id
            """, row => new Session(PersonAt(row), (Provider)row.Int(4), row.Bool(3), row.MaybeId(5))).SingleOrDefault();

    private Session? CurrentSession(SqliteConnection db, SqliteTransaction tx) =>
        _readServerSession is null ? LocalSession(db, tx) : _readServerSession(db, tx);

    internal static Session LocalActor(SqliteConnection db, SqliteTransaction tx) => RequireActor(LocalSession(db, tx), true);

    private Session Actor(SqliteConnection db, SqliteTransaction tx, bool verified = true) =>
        RequireActor(CurrentSession(db, tx), verified);

    private static Session RequireActor(Session? session, bool verified)
    {
        if (session is null)
            throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
        Rules.Require(!verified || session.Verified, ErrorCode.Forbidden, "VerifyFirst");
        return session;
    }

    internal static Person PersonAt(SqliteDataReader row, int i = 0) => new(row.Id(i), row.Text(i + 1), row.Text(i + 2));

    internal static Person? FindPerson(SqliteConnection db, SqliteTransaction tx, string email) =>
        db.Rows(tx, "SELECT id,name,email FROM users WHERE email=$email COLLATE NOCASE",
            row => PersonAt(row), ("$email", NormalizeEmail(email))).SingleOrDefault();

    private static Permission Permissions(SqliteConnection db, SqliteTransaction tx, Guid gym, Guid actor) =>
        (Permission)db.Count(tx, "SELECT COALESCE((SELECT permissions FROM grants WHERE gym=$gym AND user_id=$actor),0)",
            ("$gym", gym), ("$actor", actor));

    private static AccessStatus Access(SqliteConnection db, SqliteTransaction tx, Guid gym, Guid actor) =>
        (AccessStatus)db.Count(tx, "SELECT COALESCE((SELECT status FROM gym_access WHERE gym=$gym AND user_id=$actor),0)",
            ("$gym", gym), ("$actor", actor));

    internal static void RequireAccess(SqliteConnection db, SqliteTransaction tx, Guid gym, Guid actor) =>
        Rules.Require(Access(db, tx, gym, actor) == AccessStatus.Approved, ErrorCode.Forbidden, "GymAccessRequired");

    private Guid RequirePermission(SqliteConnection db, SqliteTransaction tx, Guid gym, Permission permission)
    {
        var actor = Actor(db, tx).Person.Id;
        RequireAccess(db, tx, gym, actor);
        Rules.Require(Rules.CanManage(Permissions(db, tx, gym, actor), permission), ErrorCode.Forbidden, "PermissionRequired");
        return actor;
    }

    internal static void RequireWorkoutOwner(SqliteConnection db, SqliteTransaction tx, Session session, Guid owner)
    {
        var actor = session.Person.Id;
        Rules.Require(session.GymId.HasValue, ErrorCode.Forbidden, "GymAccessRequired");
        RequireAccess(db, tx, session.GymId!.Value, actor);

        Rules.Require(CanUseWorkoutOwner(db, tx, session, owner), ErrorCode.Revoked, "CoachAccessEnded");
    }

    private static bool CanUseWorkoutOwner(SqliteConnection db, SqliteTransaction tx, Session session, Guid owner)
    {
        var actor = session.Person.Id;
        if (actor == owner)
            return true;
        return db.Count(tx, """
            SELECT count(*) FROM coaches c JOIN gym_access a ON a.gym=c.gym AND a.user_id=c.trainer
            JOIN grants g ON g.gym=c.gym AND g.user_id=c.trainer
            WHERE c.trainer=$actor AND c.client=$owner AND c.ended IS NULL AND a.status=2 AND (g.permissions & 1)<>0
            """, ("$actor", actor), ("$owner", owner)) == 1;
    }

    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static T? Receipt<T>(SqliteConnection db, SqliteTransaction tx, Guid actor, Guid id,
        string kind, string hash) where T : class
    {
        var stored = db.Rows(tx, "SELECT kind,hash,body FROM receipts WHERE actor=$actor AND id=$id",
            row => (Kind: row.Text(0), Hash: row.Text(1), Body: row.Text(2)), ("$actor", actor), ("$id", id)).SingleOrDefault();
        if (stored.Kind is null)
            return null;
        Rules.Require(stored.Kind == kind && stored.Hash == hash, ErrorCode.Conflict, "OperationConflict");
        return WireJson.Read<T>(stored.Body);
    }

    private static void Record<T>(SqliteConnection db, SqliteTransaction tx, Guid actor, Guid id,
        string kind, string hash, T value) =>
        db.Run(tx, "INSERT INTO receipts VALUES($actor,$id,$hash,$kind,$body)",
            ("$actor", actor), ("$id", id), ("$hash", hash), ("$kind", kind), ("$body", WireJson.Write(value)));

    private void Notify(SqliteConnection db, SqliteTransaction tx, Guid recipient,
        string kind, string title, string body, Guid? gym, Guid? target)
    {
        var id = Guid.NewGuid();
        db.Run(tx, "INSERT INTO inbox VALUES($id,$user,$kind,$title,$body,$gym,$target,$now,0)",
            ("$id", id), ("$user", recipient), ("$kind", kind), ("$title", title), ("$body", body),
            ("$gym", gym), ("$target", target), ("$now", Now));
        var prefs = PreferencesIn(db, tx, recipient);
        var result = faults.Consume(DemoFault.DeliveryFailure) ? "simulated-failure" : "simulated";
        if (prefs.Push)
            RecordDelivery("push");
        if (prefs.Email)
            RecordDelivery("email");

        void RecordDelivery(string channel) =>
            db.Run(tx, "INSERT INTO delivery_attempts VALUES($message,$channel,$result,$time)",
                ("$message", id), ("$channel", channel), ("$result", result), ("$time", Now));
    }

    public void FailNext(DemoFault fault) => faults.Set(fault);
    public void Advance(TimeSpan duration) => time.Advance(duration);
    public async Task ResetAsync(CancellationToken ct = default)
    {
        time.Reset();
        faults.Set(DemoFault.None);
        await database.ResetDemoAsync(ct);
    }
}
