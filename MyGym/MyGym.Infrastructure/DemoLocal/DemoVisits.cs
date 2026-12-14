using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    private const string EntitlementQuery = """
        SELECT e.id,m.gym,m.user_id,e.name,e.kind,e.valid_from,e.valid_until,
            e.initial+(SELECT COALESCE(sum(delta),0) FROM ledger WHERE entitlement=e.id),e.enabled,e.product,e.areas,e.price_cents
        FROM entitlements e JOIN member_records m ON e.member=m.id
        """;

    private const string VisitQuery = """
        SELECT v.id,v.gym,v.user_id,g.name,g.zone,v.entry,v.exit,v.closed,v.source,v.version,v.area,p.entitlement,pe.partner
        FROM visits v JOIN gyms g ON v.gym=g.id LEFT JOIN entry_passes p ON p.id=v.pass
        LEFT JOIN partner_entries pe ON pe.visit=v.id
        """;

    private static Entitlement EntitlementAt(SqliteDataReader r) => new(r.Id(0), r.Id(1), r.Id(2), r.Text(3),
        (EntitlementKind)r.Int(4), r.Time(5), r.Time(6), r.IsDBNull(7) ? null : r.Int(7), r.Bool(8))
    {
        ProductId = r.MaybeId(9), Areas = (EntryArea)r.Int(10), PriceCents = r.IsDBNull(11) ? null : r.Int(11)
    };

    private static Visit VisitAt(SqliteDataReader r) => new(r.Id(0), r.Id(1), r.Id(2), r.Text(3), r.Text(4),
        r.Time(5), r.MaybeTime(6), r.MaybeTime(7), (ExitSource)r.Int(8), r.Int(9))
    {
        Area = r.IsDBNull(10) ? null : (EntryArea)r.Int(10), EntitlementId = r.MaybeId(11),
        Partner = r.IsDBNull(12) ? null : (EntryPartner)r.Int(12)
    };

    public Task<Entitlement[]> GetMembershipsAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            RequireAccess(db, tx, gymId, actor);
            return db.Rows(tx, EntitlementQuery + " WHERE m.gym=$gym AND m.user_id=$user ORDER BY e.valid_until",
                EntitlementAt, ("$gym", gymId), ("$user", actor));
        }, ct);

    public Task<MemberRecord[]> FindMembersAsync(Guid gymId, string search, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.MembershipPair);
            return db.Rows(tx, "SELECT id,number,name,user_id FROM member_records WHERE gym=$gym ORDER BY name",
                r => new MemberRecord(r.Id(0), r.Text(1), r.Text(2), r.MaybeId(3)), ("$gym", gymId))
                .Where(m => m.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                    m.MemberNumber.Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
        }, ct);

    public Task PairMembershipAsync(Guid gymId, Guid memberId, string email, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.MembershipPair);
            var person = FindPerson(db, tx, email) ?? throw new GymException(ErrorCode.NotFound, "MemberNotFound");
            RequireAccess(db, tx, gymId, person.Id);
            var rows = db.Run(tx, "UPDATE member_records SET user_id=$user WHERE gym=$gym AND id=$member AND (user_id IS NULL OR user_id=$user)",
                ("$user", person.Id), ("$gym", gymId), ("$member", memberId));
            Rules.Require(rows == 1, ErrorCode.Conflict, "MembershipAlreadyPaired");
            return rows;
        }, ct);

    public Task<EntryPass> IssueEntryPassAsync(Guid gymId, Guid entitlementId, CancellationToken ct = default) =>
        IssueEntryPassAsync(gymId, entitlementId, demo: true, ct);

    public Task<EntryPass> IssueEntryPassAsync(Guid gymId, Guid entitlementId, bool demo, CancellationToken ct) =>
        Write((db, tx) =>
        {
            var user = Actor(db, tx).Person.Id;
            RequireAccess(db, tx, gymId, user);
            RequireEntitlement(db, tx, gymId, user, entitlementId);
            CloseDayBoundaries(db, tx, user, gymId);
            RequireNoOpenVisit(db, tx, user, gymId);
            var id = Guid.NewGuid();
            var expiry = Now.AddMinutes(2);
            db.Run(tx, "INSERT INTO entry_passes VALUES($id,$user,$gym,$entitlement,$expiry)",
                ("$id", id), ("$user", user), ("$gym", gymId), ("$entitlement", entitlementId), ("$expiry", expiry));
            var prefix = demo ? "mygym-demo" : "mygym-entry";
            return new EntryPass(id, gymId, entitlementId, expiry, $"{prefix}:v1:{id:N}:{expiry.ToUnixTimeSeconds()}");
        }, ct);

    public Task<Visit> ConfirmEntryAsync(Guid passId, Guid eventId, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var user = Actor(db, tx).Person.Id;
            var pass = EntryPassFor(db, tx, passId, user: user);
            RequireAccess(db, tx, pass.Gym, user);
            return ConfirmPass(db, tx, passId, pass, eventId, null, null);
        }, ct);

    public Task<Visit> ConfirmMembershipEntryAsync(Guid gymId, Guid passId, EntryConfirmation request, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var staff = RequirePermission(db, tx, gymId, Permission.EntryConfirm);
            var pass = EntryPassFor(db, tx, passId, gym: gymId);
            RequireVerifiedMember(db, tx, gymId, pass.User);
            return ConfirmPass(db, tx, passId, pass, request.OperationId, request.Area, staff);
        }, ct);

    private Visit ConfirmPass(SqliteConnection db, SqliteTransaction tx, Guid passId, IssuedPass pass, Guid operation,
        EntryArea? requestedArea, Guid? staff)
    {
        Rules.Require(operation != Guid.Empty, ErrorCode.Validation, "OperationConflict");
        var hash = Hash(requestedArea is { } provided ? $"{passId:D}|{(int)provided}" : passId.ToString("D"));
        if (FindVisitEvent(db, tx, "entry", operation, hash) is { } repeated)
            return repeated;
        var now = Now;
        Rules.Require(pass.Expires > now, ErrorCode.Validation, "PassExpired");
        Rules.Require(db.Count(tx, "SELECT count(*) FROM visits WHERE pass=$id", ("$id", passId)) == 0,
            ErrorCode.Conflict, "PassUsed");
        var entitlement = RequireEntitlement(db, tx, pass.Gym, pass.User, pass.Entitlement);
        var area = requestedArea ?? Enum.GetValues<EntryArea>().First(value => MembershipRules.Covers(entitlement.Areas, value));
        Rules.Require(MembershipRules.Covers(entitlement.Areas, area), ErrorCode.Forbidden, "EntryAreaNotCovered");
        CloseDayBoundaries(db, tx, pass.User, pass.Gym);
        RequireNoOpenVisit(db, tx, pass.User, pass.Gym);
        var id = RecordEntry(db, tx, pass.Gym, pass.User, passId, area, staff, now);
        if (entitlement.Kind == EntitlementKind.Count)
            db.Run(tx, "INSERT INTO ledger VALUES($id,$entitlement,-1,$event,$now,'entry')",
                ("$id", Guid.NewGuid()), ("$entitlement", entitlement.Id), ("$event", operation), ("$now", now));
        RecordVisitEvent(db, tx, "entry", operation, hash, id);
        return VisitIn(db, tx, id);
    }

    private static Guid RecordEntry(SqliteConnection db, SqliteTransaction tx, Guid gym, Guid user, Guid? passId, EntryArea area,
        Guid? staff, DateTimeOffset now)
    {
        var id = Guid.NewGuid();
        db.Run(tx, """
            INSERT INTO visits(id,user_id,gym,pass,entry,source,area,entry_actor) VALUES($id,$user,$gym,$pass,$now,0,$area,$staff)
            """, ("$id", id), ("$user", user), ("$gym", gym), ("$pass", passId), ("$now", now), ("$area", area), ("$staff", staff));
        return id;
    }

    private sealed record IssuedPass(Guid Gym, Guid User, Guid Entitlement, DateTimeOffset Expires);

    private static IssuedPass EntryPassFor(SqliteConnection db, SqliteTransaction tx, Guid id, Guid? user = null, Guid? gym = null) =>
        db.Rows(tx, """
            SELECT gym,user_id,entitlement,expires FROM entry_passes
            WHERE id=$pass AND ($user IS NULL OR user_id=$user) AND ($gym IS NULL OR gym=$gym)
            """, row => new IssuedPass(row.Id(0), row.Id(1), row.Id(2), row.Time(3)),
            ("$pass", id), ("$user", user), ("$gym", gym)).SingleOrDefault() ??
        throw new GymException(ErrorCode.NotFound, "PassNotFound");

    public Task<Visit[]> GetVisitsAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var user = Actor(db, tx).Person.Id;
            RequireAccess(db, tx, gymId, user);
            CloseDayBoundaries(db, tx, user, gymId);
            return db.Rows(tx, VisitQuery + " WHERE v.user_id=$user AND v.gym=$gym ORDER BY v.entry DESC",
                VisitAt, ("$user", user), ("$gym", gymId));
        }, ct);

    public Task<Visit[]> GetGymVisitsAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.VisitCorrect);
            CloseDayBoundaries(db, tx, null, gymId);
            return db.Rows(tx, VisitQuery + " WHERE v.gym=$gym ORDER BY v.entry DESC LIMIT 100", VisitAt, ("$gym", gymId));
        }, ct);

    public Task EndVisitAsync(Guid visitId, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            var visit = VisitIn(db, tx, visitId);
            Rules.Require(visit.UserId == actor, ErrorCode.Forbidden, "PermissionRequired");
            RequireAccess(db, tx, visit.GymId, actor);
            CloseDayBoundaries(db, tx, actor, visit.GymId);
            visit = VisitIn(db, tx, visitId);
            if (visit.ClosedAt.HasValue)
                return visit;
            return UpdateVisit(db, tx, visit, Now, ExitSource.Manual, actor, "Ručný odchod");
        }, ct);

    public Task<VisitExitPass> IssueExitPassAsync(Guid visitId, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            var visit = VisitIn(db, tx, visitId);
            Rules.Require(visit.UserId == actor, ErrorCode.Forbidden, "PermissionRequired");
            RequireAccess(db, tx, visit.GymId, actor);
            var now = Now;
            Rules.Require(visit.ClosedAt is null && Rules.LocalDate(visit.EnteredAt, visit.TimeZoneId) ==
                Rules.LocalDate(now, visit.TimeZoneId), ErrorCode.Conflict, "VisitAlreadyClosed");
            db.Run(tx, "DELETE FROM visit_exit_passes WHERE visit=$visit AND used=0 AND expires<=$now", ("$visit", visitId), ("$now", now));
            var id = Guid.NewGuid();
            var expiry = now.AddMinutes(2);
            db.Run(tx, "INSERT INTO visit_exit_passes(id,visit,expires) VALUES($id,$visit,$expiry)",
                ("$id", id), ("$visit", visitId), ("$expiry", expiry));
            return new VisitExitPass(id, visitId, expiry, $"mygym-exit:v1:{id:N}:{expiry.ToUnixTimeSeconds()}");
        }, ct);

    public Task<Visit> ConfirmReaderExitAsync(Guid gymId, Guid passId, Guid operation, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var staff = RequirePermission(db, tx, gymId, Permission.EntryConfirm);
            Rules.Require(operation != Guid.Empty, ErrorCode.Validation, "OperationConflict");
            var pass = db.Rows(tx, """
                SELECT p.visit,p.expires,p.used FROM visit_exit_passes p JOIN visits v ON v.id=p.visit
                WHERE p.id=$id AND v.gym=$gym
                """, row => (Visit: row.Id(0), Expires: row.Time(1), Used: row.Bool(2)),
                ("$id", passId), ("$gym", gymId)).SingleOrDefault();
            Rules.Require(pass.Visit != Guid.Empty, ErrorCode.NotFound, "PassNotFound");
            var hash = Hash(passId.ToString("D"));
            if (FindVisitEvent(db, tx, "reader-exit", operation, hash) is { } repeated)
                return repeated;
            Rules.Require(pass.Expires > Now && !pass.Used, ErrorCode.Conflict, pass.Used ? "PassUsed" : "PassExpired");
            var visit = VisitIn(db, tx, pass.Visit);
            Rules.Require(visit.Source is ExitSource.Open or ExitSource.Manual or ExitSource.DayBoundaryUnknownExit,
                ErrorCode.Conflict, "VisitAlreadyClosed");
            var updated = UpdateVisit(db, tx, visit, Now, ExitSource.System, staff, "Odchod potvrdený pri čítačke");
            db.Run(tx, "UPDATE visit_exit_passes SET used=1 WHERE id=$id", ("$id", passId));
            RecordVisitEvent(db, tx, "reader-exit", operation, hash, updated.Id);
            return updated;
        }, ct);

    public Task<Visit> ConfirmExitAsync(Guid visitId, Guid eventId, DateTimeOffset exit, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            var visit = VisitIn(db, tx, visitId);
            Rules.Require(visit.UserId == actor, ErrorCode.Forbidden, "PermissionRequired");
            RequireAccess(db, tx, visit.GymId, actor);
            var hash = Hash($"{visitId:D}:{exit.ToUnixTimeMilliseconds()}");
            if (FindVisitEvent(db, tx, "exit", eventId, hash) is { } repeated)
                return repeated;
            Rules.Require(visit.Source is not ExitSource.Correction, ErrorCode.Conflict, "VisitCorrected");
            var result = UpdateVisit(db, tx, visit, exit, ExitSource.System, null, "Simulovaný odchod z čítačky");
            RecordVisitEvent(db, tx, "exit", eventId, hash, visitId);
            return result;
        }, ct);

    public Task CorrectVisitAsync(VisitCorrection correction, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var visit = VisitIn(db, tx, correction.VisitId);
            var actor = RequirePermission(db, tx, visit.GymId, Permission.VisitCorrect);
            Rules.CheckVersion(correction.Version, visit.Version);
            Rules.Require(!string.IsNullOrWhiteSpace(correction.Reason), ErrorCode.Validation, "ReasonRequired");
            return UpdateVisit(db, tx, visit, correction.ExitedAt, ExitSource.Correction, actor, correction.Reason.Trim());
        }, ct);

    private Entitlement RequireEntitlement(SqliteConnection db, SqliteTransaction tx, Guid gym, Guid user, Guid id)
    {
        var entitlement = db.Rows(tx, EntitlementQuery + " WHERE e.id=$id AND m.gym=$gym AND m.user_id=$user",
            EntitlementAt, ("$id", id), ("$gym", gym), ("$user", user)).SingleOrDefault();
        Rules.Require(entitlement?.IsUsable(Now) == true, ErrorCode.Validation, "EntitlementInvalid");
        return entitlement!;
    }

    private static void RequireNoOpenVisit(SqliteConnection db, SqliteTransaction tx, Guid user, Guid gym) =>
        Rules.Require(db.Count(tx, "SELECT count(*) FROM visits WHERE user_id=$user AND gym=$gym AND closed IS NULL",
            ("$user", user), ("$gym", gym)) == 0, ErrorCode.Conflict, "ActiveVisit");

    private static Visit VisitIn(SqliteConnection db, SqliteTransaction tx, Guid id) =>
        db.Rows(tx, VisitQuery + " WHERE v.id=$id", VisitAt, ("$id", id)).SingleOrDefault() ??
        throw new GymException(ErrorCode.NotFound, "VisitNotFound");

    private void CloseDayBoundaries(SqliteConnection db, SqliteTransaction tx, Guid? user, Guid gym)
    {
        var visits = db.Rows(tx, VisitQuery + " WHERE ($user IS NULL OR v.user_id=$user) AND v.gym=$gym AND v.closed IS NULL",
            VisitAt, ("$user", user), ("$gym", gym));
        var now = Now;
        foreach (var visit in visits.Where(v => Rules.LocalDate(v.EnteredAt, v.TimeZoneId) < Rules.LocalDate(now, v.TimeZoneId)))
            UpdateVisit(db, tx, visit, null, ExitSource.DayBoundaryUnknownExit, null, "Uzáver po polnoci");
    }

    private Visit UpdateVisit(SqliteConnection db, SqliteTransaction tx, Visit visit, DateTimeOffset? exit,
        ExitSource source, Guid? actor, string reason)
    {
        var now = Now;
        Rules.Require(!exit.HasValue || exit >= visit.EnteredAt && exit <= now, ErrorCode.Validation, "InvalidExit");
        var version = visit.Version + 1;
        db.Run(tx, "UPDATE visits SET exit=$exit,closed=$now,source=$source,version=$version WHERE id=$id",
            ("$exit", exit), ("$now", now), ("$source", source), ("$version", version), ("$id", visit.Id));
        db.Run(tx, "INSERT INTO visit_revisions VALUES($id,$version,$actor,$previous,$exit,$now,$reason)",
            ("$id", visit.Id), ("$version", version), ("$actor", actor), ("$previous", visit.ExitedAt),
            ("$exit", exit), ("$now", now), ("$reason", reason));
        return VisitIn(db, tx, visit.Id);
    }

    private static Visit? FindVisitEvent(SqliteConnection db, SqliteTransaction tx, string source, Guid id, string hash)
    {
        var result = db.Rows(tx, "SELECT request_hash,visit FROM entry_events WHERE source=$source AND id=$id",
            r => (Hash: r.Text(0), Visit: r.Id(1)), ("$source", source), ("$id", id)).SingleOrDefault();
        if (result.Hash is null)
            return null;
        Rules.Require(result.Hash == hash, ErrorCode.Conflict, "OperationConflict");
        return VisitIn(db, tx, result.Visit);
    }

    private static void RecordVisitEvent(SqliteConnection db, SqliteTransaction tx, string source, Guid id, string hash, Guid visit) =>
        db.Run(tx, "INSERT INTO entry_events VALUES($source,$id,$hash,$visit)",
            ("$source", source), ("$id", id), ("$hash", hash), ("$visit", visit));
}
