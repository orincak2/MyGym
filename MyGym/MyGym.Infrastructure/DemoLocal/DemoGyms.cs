using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    private const string GymQuery = """
        SELECT g.id,g.name,g.zone,g.address,g.icon,COALESCE(a.status,0),COALESCE(p.permissions,0),
            f.gym IS NOT NULL,g.approval,g.weekly_opening_hours,t.body FROM gyms g
        LEFT JOIN gym_access a ON a.gym=g.id AND a.user_id=$user
        LEFT JOIN grants p ON p.gym=g.id AND p.user_id=$user AND a.status=2
        LEFT JOIN gym_favorites f ON f.gym=g.id AND f.user_id=$user
        LEFT JOIN themes t ON t.gym=g.id
        """;

    private static Gym GymAt(SqliteDataReader row) => new(row.Id(0), row.Text(1), row.Text(2), row.Text(3),
        row.Text(4), (AccessStatus)row.Int(5), (Permission)row.Int(6), row.Bool(7), row.Bool(8))
        { WeeklyOpeningHours = row.IsDBNull(9) ? null : WireJson.Read<GymOpeningInterval[]>(row.Text(9)) };

    private static Gym GymForPicker(SqliteDataReader row)
    {
        var gym = GymAt(row);
        if (row.IsDBNull(10))
            return gym;

        var theme = WireJson.Read<GymTheme>(row.Text(10));
        return ThemeRules.IsValid(theme) ? gym with { PickerColors = new(theme.Light, theme.Dark) } : gym;
    }

    private static Gym GymIn(SqliteConnection db, SqliteTransaction tx, Guid id, Guid user) =>
        db.Rows(tx, GymQuery + " WHERE g.id=$id", GymAt, ("$id", id), ("$user", user)).SingleOrDefault() ??
        throw new GymException(ErrorCode.NotFound, "GymNotFound");

    public Task<Gym[]> SearchGymsAsync(string search, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var user = Actor(db, tx).Person.Id;
            return db.Rows(tx, GymQuery + " ORDER BY f.gym IS NOT NULL DESC,g.name,g.id", GymForPicker, ("$user", user))
                .Where(gym => gym.Name.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase) ||
                    gym.Address.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
        }, ct);

    public Task<Gym> RequestAccessAsync(Guid gymId, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var user = Actor(db, tx).Person.Id;
            var gym = GymIn(db, tx, gymId, user);
            if (gym.Access == AccessStatus.None)
            {
                db.Run(tx, "INSERT INTO gym_access VALUES($gym,$user,$status)",
                    ("$gym", gymId), ("$user", user),
                    ("$status", gym.RequiresApproval ? AccessStatus.Pending : AccessStatus.Approved));
            }
            return GymIn(db, tx, gymId, user);
        }, ct);

    public Task SetGymFavoriteAsync(Guid gymId, bool favorite, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var user = Actor(db, tx).Person.Id;
            _ = GymIn(db, tx, gymId, user);
            return db.Run(tx, favorite ? "INSERT OR IGNORE INTO gym_favorites VALUES($user,$gym)" :
                "DELETE FROM gym_favorites WHERE gym=$gym AND user_id=$user", ("$user", user), ("$gym", gymId));
        }, ct);

    public Task<SwitchReceipt> SwitchAsync(SwitchRequest request, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var session = Actor(db, tx);
            var actor = session.Person.Id;
            var hash = Hash(WireJson.Write(request));
            if (Receipt<SwitchReceipt>(db, tx, actor, request.OperationId, "switch", hash) is { } repeat)
                return repeat;

            RequireAccess(db, tx, request.GymId, actor);
            var drafts = db.Rows(tx, """
                SELECT body FROM drafts WHERE actor=$actor AND json_extract(body,'$.gymId')=$gym
                """, row => WireJson.Read<WorkoutDraft>(row.Text(0)), ("$actor", actor), ("$gym", session.GymId));

            if (request.Finish is { } finish)
            {
                Rules.Require(finish.OperationId == request.OperationId && (finish.TargetGymId ?? session.GymId) == request.GymId,
                    ErrorCode.Validation, "OperationConflict");
                var workout = finish.Workout;
                if (_readServerSession is null)
                {
                    var draft = drafts.SingleOrDefault(d => d.Id == finish.DraftId);
                    Rules.Require(draft?.Finish is { Submitted: true } pending &&
                        pending.OperationId == finish.OperationId && Hash(WireJson.Write(new SwitchRequest(
                            pending.OperationId, request.GymId, pending))) == hash,
                        ErrorCode.Conflict, "DraftChanged");
                    RequireWorkoutOwner(db, tx, session, draft!.OwnerId);
                    db.Run(tx, "DELETE FROM drafts WHERE actor=$actor AND id=$id", ("$actor", actor), ("$id", draft.Id));
                }
                else
                {
                    workout = ValidateRemoteFinish(db, tx, session, finish);
                }

                if (workout is not null)
                    InsertWorkout(db, tx, workout);
            }
            else
            {
                Rules.Require(session.GymId == request.GymId || !drafts.Any(d => CanUseWorkoutOwner(db, tx, session, d.OwnerId)),
                    ErrorCode.Conflict, "FinishWorkoutFirst");
            }

            if (session.GymId != request.GymId)
            {
                db.Run(tx, """
                    INSERT INTO active_gym(user_id,gym) VALUES($actor,$gym)
                    ON CONFLICT(user_id) DO UPDATE SET gym=excluded.gym,version=active_gym.version+1
                    """, ("$actor", actor), ("$gym", request.GymId));
            }
            var result = new SwitchReceipt(request.OperationId, request.GymId, request.Finish?.Workout?.Id);
            Record(db, tx, actor, request.OperationId, "switch", hash, result);
            return result;
        }, ct);

    public Task<SwitchReceipt?> FindOperationAsync(Guid operationId, CancellationToken ct = default) =>
        Read((db, tx) => db.Rows(tx, "SELECT body FROM receipts WHERE actor=$actor AND id=$id AND kind='switch'",
            row => WireJson.Read<SwitchReceipt>(row.Text(0)), ("$actor", Actor(db, tx).Person.Id),
            ("$id", operationId)).SingleOrDefault(), ct);

    public Task<GymTheme> GetThemeAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequireAccess(db, tx, gymId, Actor(db, tx).Person.Id);
            return ThemeIn(db, tx, gymId);
        }, ct);

    public Task<GymTheme> SaveThemeAsync(GymTheme theme, CancellationToken ct = default) =>
        SaveThemeAsync(theme, null, ct);

    public Task<GymTheme> SaveThemeAsync(GymTheme theme, Guid? operationId, CancellationToken ct) =>
        Write((db, tx) =>
        {
            const string operation = "save-theme";
            var actor = RequirePermission(db, tx, theme.GymId, Permission.ThemeManage);
            Rules.Require(ThemeRules.IsValid(theme), ErrorCode.Validation, "InvalidTheme");
            var hash = operationId.HasValue ? Hash(WireJson.Write(theme)) : "";
            if (operationId is { } id && Receipt<GymTheme>(db, tx, actor, id, operation, hash) is { } receipt)
                return receipt;

            var current = ThemeIn(db, tx, theme.GymId);
            Rules.CheckVersion(theme.Version, current.Version);
            var updated = theme with
            {
                Version = theme.Version + 1,
                CardOutline = theme.CardOutline ?? current.CardOutline,
                Buttons = theme.Buttons ?? current.Buttons
            };
            if (theme.Radius == current.Radius)
                updated = updated with
                {
                    CardRadius = theme.CardRadius ?? current.CardRadius,
                    ButtonRadius = theme.ButtonRadius ?? current.ButtonRadius
                };
            Rules.Require(ThemeRules.IsValid(updated), ErrorCode.Validation, "InvalidTheme");
            db.Run(tx, """
                INSERT INTO themes VALUES($gym,$version,$body)
                ON CONFLICT(gym) DO UPDATE SET version=excluded.version,body=excluded.body
                """, ("$gym", theme.GymId), ("$version", updated.Version), ("$body", WireJson.Write(updated)));
            if (operationId is { } operationKey)
                Record(db, tx, actor, operationKey, operation, hash, updated);
            return updated;
        }, ct);

    private static GymTheme ThemeIn(SqliteConnection db, SqliteTransaction tx, Guid gymId) =>
        db.Rows(tx, "SELECT body FROM themes WHERE gym=$gym", row => WireJson.Read<GymTheme>(row.Text(0)),
            ("$gym", gymId)).SingleOrDefault() ?? ThemeRules.Default(gymId);

    public Task<AccessRequest[]> GetAccessRequestsAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.AccessApprove);
            return db.Rows(tx, """
                SELECT u.id,u.name,u.email,a.status FROM gym_access a
                JOIN users u ON u.id=a.user_id WHERE a.gym=$gym ORDER BY a.status,u.name
                """, row => new AccessRequest(PersonAt(row), (AccessStatus)row.Int(3)), ("$gym", gymId));
        }, ct);

    public Task DecideAccessAsync(Guid gymId, Guid userId, AccessStatus status, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = RequirePermission(db, tx, gymId, Permission.AccessApprove);
            Rules.Require(userId != actor && status is AccessStatus.Approved or AccessStatus.Rejected or AccessStatus.Revoked,
                ErrorCode.Validation, "InvalidAccessDecision");
            Rules.Require((Permissions(db, tx, gymId, userId) & Permission.Admin) == 0,
                ErrorCode.Forbidden, "PermissionRequired");
            var updated = db.Run(tx, "UPDATE gym_access SET status=$status WHERE gym=$gym AND user_id=$user",
                ("$status", status), ("$gym", gymId), ("$user", userId));
            Rules.Require(updated == 1, ErrorCode.NotFound, "AccessNotFound");
            Notify(db, tx, userId, "access", "Prístup do fitka", status == AccessStatus.Approved ?
                "Fitko schválilo tvoj prístup." : "Stav prístupu do fitka sa zmenil.", gymId, null);
            return updated;
        }, ct);

    public Task<Grant[]> GetGrantsAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.Admin);
            return db.Rows(tx, """
                SELECT u.id,u.name,u.email,COALESCE(g.permissions,0) FROM gym_access a
                JOIN users u ON u.id=a.user_id LEFT JOIN grants g ON g.gym=a.gym AND g.user_id=u.id
                WHERE a.gym=$gym AND a.status=2 ORDER BY u.name
                """, row => new Grant(PersonAt(row), (Permission)row.Int(3)), ("$gym", gymId));
        }, ct);

    public Task SetGrantAsync(Guid gymId, Guid userId, Permission permissions, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = RequirePermission(db, tx, gymId, Permission.Admin);
            var previous = Permissions(db, tx, gymId, userId);
            const Permission delegable = Permission.Coach | Permission.AccessApprove | Permission.MembershipPair | Permission.VisitCorrect |
                Permission.ScheduleManage | Permission.AttendanceManage | Permission.CatalogManage | Permission.ThemeManage |
                Permission.MembershipManage | Permission.EntryConfirm;
            Rules.Require(userId != actor && (permissions & ~delegable) == 0 && (previous & Permission.Admin) == 0,
                ErrorCode.Forbidden, "PermissionRequired");
            RequireAccess(db, tx, gymId, userId);
            return db.Run(tx, permissions == Permission.None ? "DELETE FROM grants WHERE gym=$gym AND user_id=$user" :
                "INSERT INTO grants VALUES($gym,$user,$permissions) ON CONFLICT(gym,user_id) DO UPDATE SET permissions=excluded.permissions",
                ("$gym", gymId), ("$user", userId), ("$permissions", permissions));
        }, ct);

    public Task<InboxMessage[]> GetInboxAsync(CancellationToken ct = default) =>
        Read((db, tx) => db.Rows(tx, """
            SELECT id,kind,title,body,gym,target,created,read FROM inbox WHERE user_id=$user ORDER BY created DESC,id
            """, row => new InboxMessage(row.Id(0), row.Text(1), row.Text(2), row.Text(3), row.MaybeId(4),
                row.MaybeId(5), row.Time(6), row.Bool(7)), ("$user", Actor(db, tx).Person.Id)), ct);

    public Task MarkReadAsync(Guid messageId, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var rows = db.Run(tx, "UPDATE inbox SET read=1 WHERE id=$id AND user_id=$user",
                ("$id", messageId), ("$user", Actor(db, tx).Person.Id));
            Rules.Require(rows == 1, ErrorCode.NotFound, "MessageNotFound");
            return rows;
        }, ct);

    public Task<NotificationPreferences> GetNotificationPreferencesAsync(CancellationToken ct = default) =>
        Read((db, tx) => PreferencesIn(db, tx, Actor(db, tx).Person.Id), ct);

    private static NotificationPreferences PreferencesIn(SqliteConnection db, SqliteTransaction tx, Guid userId) =>
        db.Rows(tx, "SELECT push,email FROM notification_prefs WHERE user_id=$user",
            row => new NotificationPreferences(row.Bool(0), row.Bool(1)), ("$user", userId)).SingleOrDefault() ?? new(true, false);

    public Task SaveNotificationPreferencesAsync(NotificationPreferences preferences, CancellationToken ct = default) =>
        Write((db, tx) => db.Run(tx, """
            INSERT INTO notification_prefs VALUES($user,$push,$email)
            ON CONFLICT(user_id) DO UPDATE SET push=excluded.push,email=excluded.email
            """, ("$user", Actor(db, tx).Person.Id), ("$push", preferences.Push), ("$email", preferences.Email)), ct);
}
