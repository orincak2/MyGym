using System.Globalization;
using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    public Task AuthorizeWorkoutAsync(Guid ownerId, Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var session = Actor(db, tx);
            RequireWorkoutOwner(db, tx, session, ownerId);
            Rules.Require(session.GymId == gymId, ErrorCode.Conflict, "GymChanged");
            return true;
        }, ct);

    public Task<Workout[]> GetHistoryAsync(HistoryQuery query, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequireWorkoutOwner(db, tx, Actor(db, tx), query.OwnerId);
            return db.Rows(tx, """
                SELECT w.body FROM workouts w WHERE w.owner=$owner AND ($gym IS NULL OR w.gym=$gym)
                    AND ($from IS NULL OR w.day>=$from) AND ($to IS NULL OR w.day<$to)
                    AND ($exercise IS NULL AND $option IS NULL OR EXISTS(
                        SELECT 1 FROM workout_sets s WHERE s.workout=w.id
                        AND ($exercise IS NULL OR s.exercise=$exercise) AND ($option IS NULL OR s.option_id=$option)))
                ORDER BY day DESC,start DESC,w.id LIMIT $limit OFFSET $offset
                """, r => WireJson.Read<Workout>(r.Text(0)), ("$owner", query.OwnerId), ("$gym", query.GymId),
                ("$from", query.From), ("$to", query.To), ("$exercise", query.ExerciseId), ("$option", query.OptionId),
                ("$limit", Math.Clamp(query.Limit, 1, 100)), ("$offset", Math.Max(0, query.Offset)));
        }, ct);

    public Task<WorkoutDetail> GetWorkoutAsync(Guid workoutId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var workout = WorkoutIn(db, tx, workoutId);
            RequireWorkoutOwner(db, tx, Actor(db, tx), workout.OwnerId);
            return WorkoutDetailIn(db, tx, workout);
        }, ct);

    public Task<WorkoutDetail> ReviseAsync(WorkoutRevision revision, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx);
            var workout = WorkoutIn(db, tx, revision.WorkoutId);
            RequireWorkoutOwner(db, tx, actor, workout.OwnerId);
            Rules.CheckVersion(revision.Version, workout.Version);
            var set = workout.Sets.SingleOrDefault(s => s.Id == revision.SetId) ??
                throw new GymException(ErrorCode.NotFound, "SetNotFound");
            Rules.Require(!string.IsNullOrWhiteSpace(revision.Reason), ErrorCode.Validation, "ReasonRequired");
            Rules.ValidateSet(set.Option, revision.Input);
            var updated = workout with { Version = workout.Version + 1,
                Sets = workout.Sets.Select(s => s.Id == set.Id ? s with { Input = revision.Input } : s).ToArray() };
            db.Run(tx, "INSERT INTO workout_audit VALUES($id,$version,$actor,$reason,$now,$body)",
                ("$id", workout.Id), ("$version", updated.Version), ("$actor", actor.Person.Id),
                ("$reason", revision.Reason.Trim()), ("$now", Now), ("$body", WireJson.Write(workout)));
            db.Run(tx, "UPDATE workouts SET version=$version,body=$body WHERE id=$id",
                ("$id", workout.Id), ("$version", updated.Version), ("$body", WireJson.Write(updated)));
            return WorkoutDetailIn(db, tx, updated);
        }, ct);

    public Task<string?> GetExerciseNoteAsync(Guid ownerId, Guid exerciseId, Guid optionId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequireWorkoutOwner(db, tx, Actor(db, tx), ownerId);
            return db.Rows(tx, "SELECT note FROM exercise_notes WHERE owner=$owner AND exercise=$ex AND option_id=$opt",
                r => r.Text(0), ("$owner", ownerId), ("$ex", exerciseId), ("$opt", optionId)).SingleOrDefault();
        }, ct);

    public Task SaveExerciseNoteAsync(Guid ownerId, Guid exerciseId, Guid optionId, string note, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            RequireWorkoutOwner(db, tx, Actor(db, tx), ownerId);
            return db.Run(tx, """
                INSERT INTO exercise_notes VALUES($owner,$ex,$opt,$note)
                ON CONFLICT(owner,exercise,option_id) DO UPDATE SET note=excluded.note
                """, ("$owner", ownerId), ("$ex", exerciseId), ("$opt", optionId), ("$note", note.Trim()));
        }, ct);

    private Workout? ValidateRemoteFinish(SqliteConnection db, SqliteTransaction tx, Session session, FinishIntent finish)
    {
        Rules.Require(session.GymId.HasValue, ErrorCode.Forbidden, "GymAccessRequired");
        var gym = GymIn(db, tx, session.GymId!.Value, session.Person.Id);
        RequireAccess(db, tx, gym.Id, session.Person.Id);
        Rules.Require(finish.Submitted && finish.DraftId != Guid.Empty && finish.DraftRevision > 0,
            ErrorCode.Validation, "DraftChanged");
        if (finish.Workout is not { } workout)
            return null;

        Rules.Require(workout.ActorId == session.Person.Id, ErrorCode.Forbidden, "PermissionRequired");
        Rules.Require(workout.GymId == gym.Id, ErrorCode.Conflict, "GymChanged");
        RequireWorkoutOwner(db, tx, session, workout.OwnerId);
        Rules.Require(workout.Id == finish.DraftId && workout.Version == 1 && !string.IsNullOrWhiteSpace(workout.Name),
            ErrorCode.Validation, "DraftChanged");
        Rules.Require(workout.PerformedOn <= Rules.LocalDate(finish.FrozenEnd, gym.TimeZoneId) &&
            workout.PerformedOn <= Rules.LocalDate(Now, gym.TimeZoneId) &&
            (workout.StartedAt is { } start ? start <= finish.FrozenEnd && workout.EndedAt == finish.FrozenEnd : workout.EndedAt is null),
            ErrorCode.Validation, "InvalidDate");

        Rules.Require(workout.Items is { Length: > 0 } && workout.Items.All(item =>
                item is not null && item.Id != Guid.Empty && item.Option is not null &&
                (item.Option.GymId is null || item.Option.GymId == gym.Id)) &&
            workout.Items.Select(item => item.Id).Distinct().Count() == workout.Items.Length,
            ErrorCode.Validation, "InvalidSet");
        var items = workout.Items.ToDictionary(item => item.Id);
        Rules.Require(workout.Sets is { Length: > 0 } && workout.Sets.All(set =>
                set is not null && set.Id != Guid.Empty && set.Ordinal > 0 &&
                set.Option is not null && (set.Option.GymId is null || set.Option.GymId == gym.Id) &&
                set.Input?.Values is not null && items.TryGetValue(set.ItemId, out var item) &&
                item.OriginalExerciseId == set.OriginalExerciseId) &&
            workout.Sets.Select(set => set.Id).Distinct().Count() == workout.Sets.Length &&
            workout.Sets.Select(set => (set.ItemId, set.Ordinal)).Distinct().Count() == workout.Sets.Length,
            ErrorCode.Validation, "InvalidSet");
        Rules.Require(db.Count(tx, "SELECT count(*) FROM workouts WHERE id=$id", ("$id", workout.Id)) == 0,
            ErrorCode.Conflict, "DraftChanged");
        return workout with { GymName = gym.Name, TimeZoneId = gym.TimeZoneId };
    }

    internal static void InsertWorkout(SqliteConnection db, SqliteTransaction tx, Workout workout)
    {
        Rules.Require(workout.Sets.Length > 0, ErrorCode.Validation, "NoSets");
        foreach (var set in workout.Sets)
            Rules.ValidateSet(set.Option, set.Input);
        db.Run(tx, "INSERT INTO workouts VALUES($id,$actor,$owner,$gym,$day,$start,$version,$body)",
            ("$id", workout.Id), ("$actor", workout.ActorId), ("$owner", workout.OwnerId),
            ("$gym", workout.GymId), ("$day", workout.PerformedOn), ("$start", workout.StartedAt),
            ("$version", workout.Version), ("$body", WireJson.Write(workout)));
        foreach (var set in workout.Sets)
            db.Run(tx, "INSERT INTO workout_sets VALUES($id,$set,$exercise,$option)", ("$id", workout.Id),
                ("$set", set.Id), ("$exercise", set.Option.ExerciseId), ("$option", set.Option.OptionId));
    }

    private static Workout WorkoutIn(SqliteConnection db, SqliteTransaction tx, Guid id) =>
        db.Rows(tx, "SELECT body FROM workouts WHERE id=$id", r => WireJson.Read<Workout>(r.Text(0)),
            ("$id", id)).SingleOrDefault() ?? throw new GymException(ErrorCode.NotFound, "WorkoutNotFound");

    private static WorkoutDetail WorkoutDetailIn(SqliteConnection db, SqliteTransaction tx, Workout workout)
    {
        var people = db.Rows(tx, "SELECT id,name FROM users WHERE id IN ($author,$owner)",
            r => (Id: r.Id(0), Name: r.Text(1)), ("$author", workout.ActorId), ("$owner", workout.OwnerId))
            .ToDictionary(person => person.Id, person => person.Name);
        return new(workout, db.Rows(tx, """
            SELECT a.actor,u.name,a.version,a.reason,a.timestamp FROM workout_audit a
            JOIN users u ON u.id=a.actor WHERE a.workout=$id ORDER BY a.version
            """, r => new AuditEntry(r.Id(0), r.Text(1), r.Int(2), r.Text(3), r.Time(4)), ("$id", workout.Id)),
            people[workout.ActorId], people[workout.OwnerId]);
    }

    private const string PlanQuery = """
        SELECT p.id,v.id,p.owner,p.author,v.version,v.body,p.archived,p.source
        FROM plans p JOIN plan_versions v ON v.plan_id=p.id
        """;
    private static Plan PlanAt(SqliteDataReader r) => new(r.Id(0), r.Id(1), r.Id(2), r.Id(3), r.Int(4),
        WireJson.Read<PlanDocument>(r.Text(5)), r.Bool(6), r.MaybeId(7));
    private static Plan PlanIn(SqliteConnection db, SqliteTransaction tx, Guid id, Guid? versionId = null) =>
        db.Rows(tx, PlanQuery + " WHERE p.id=$id AND ($version IS NULL AND p.version=v.version OR v.id=$version)",
            PlanAt, ("$id", id), ("$version", versionId)).SingleOrDefault() ??
        throw new GymException(ErrorCode.NotFound, "PlanNotFound");

    public Task<PlanList> GetPlansAsync(Guid ownerId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequireWorkoutOwner(db, tx, Actor(db, tx), ownerId);
            return PlansIn(db, tx, ownerId);
        }, ct);

    private static PlanList PlansIn(SqliteConnection db, SqliteTransaction tx, Guid ownerId)
    {
        var plans = db.Rows(tx, PlanQuery + " WHERE p.owner=$owner AND p.archived=0 AND p.version=v.version ORDER BY p.id",
            PlanAt, ("$owner", ownerId));
        var assignments = db.Rows(tx, """
            SELECT id,trainer,client,plan_id,version_id,personal_copy FROM plan_assignments WHERE client=$owner
            """, r => new AssignedPlan(r.Id(0), r.Id(1), r.Id(2), PlanIn(db, tx, r.Id(3), r.Id(4)), r.MaybeId(5)),
            ("$owner", ownerId));
        return new PlanList(plans, assignments);
    }

    public Task<PlanOverview> GetPlanOverviewAsync(Guid ownerId, Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var actor = Actor(db, tx);
            RequireWorkoutOwner(db, tx, actor, ownerId);
            Rules.Require(actor.GymId == gymId, ErrorCode.Conflict, "GymChanged");
            RequireAccess(db, tx, gymId, actor.Person.Id);
            var gym = GymIn(db, tx, gymId, actor.Person.Id);
            var plans = PlansIn(db, tx, ownerId);
            var now = Now;
            var today = Rules.LocalDate(now, gym.TimeZoneId);
            var firstDay = today.AddDays(1 - PlanRotation.DaysOfActivity);
            var own = db.Rows(tx, "SELECT id,created_at FROM plans WHERE owner=$owner AND archived=0",
                row => (Id: row.Id(0), Since: row.MaybeTime(1)), ("$owner", ownerId))
                .ToDictionary(row => row.Id, row => row.Since);
            var activeAssignments = db.Rows(tx, """
                SELECT a.id,a.assigned_at FROM plan_assignments a JOIN coaches c ON c.id=a.coach
                WHERE a.client=$owner AND c.ended IS NULL
                """, row => (Id: row.Id(0), Since: row.MaybeTime(1)), ("$owner", ownerId))
                .ToDictionary(row => row.Id, row => row.Since);
            var activeCoachPlans = plans.Assigned
                .Where(item => !item.Plan.Archived && activeAssignments.ContainsKey(item.Id)).ToArray();

            var visible = plans.Own.Select(plan => plan.Id).Concat(plans.Assigned.Select(item => item.Plan.Id)).ToHashSet();
            const string history = """
                FROM workouts w JOIN plan_versions v ON v.id=json_extract(w.body, '$.sourceVersionId')
                WHERE w.owner=$owner AND w.day<=$today
                """;
            var last = db.Rows(tx, $"SELECT v.plan_id,MAX(w.day) {history} GROUP BY v.plan_id",
                row => new PlanLastWorkout(row.Id(0), ReadWorkoutDay(row, 1)), ("$owner", ownerId), ("$today", today))
                .Where(item => visible.Contains(item.PlanId)).ToArray();
            var recent = db.Rows(tx, $"SELECT v.plan_id,w.day,w.start {history} AND w.day>=$first",
                row => new PlanWorkout(row.Id(0), ReadWorkoutDay(row, 1), row.MaybeTime(2)),
                ("$owner", ownerId), ("$today", today), ("$first", firstDay));
            var latestDates = last.ToDictionary(item => item.PlanId, item => item.PerformedOn);
            var ownCandidates = plans.Own.Where(plan => PlanRotation.DayForGym(plan, gymId) is not null)
                .ToDictionary(plan => plan.Id, plan => own[plan.Id]);
            var coachCandidates = activeCoachPlans.Where(item => PlanRotation.DayForGym(item.Plan, gymId) is not null)
                .ToDictionary(item => item.Plan.Id, item => activeAssignments[item.Id]);
            var recommendedOwn = PlanRotation.Choose(ownCandidates, recent, latestDates, today, now);
            var recommendedCoach = PlanRotation.Choose(coachCandidates, recent, latestDates, today, now, assigned: true);
            return new PlanOverview(plans, last, recommendedOwn,
                activeCoachPlans.FirstOrDefault(item => item.Plan.Id == recommendedCoach)?.Id, activeCoachPlans.Length > 0);
        }, ct);

    private static DateOnly ReadWorkoutDay(SqliteDataReader row, int ordinal) =>
        DateOnly.ParseExact(row.Text(ordinal), "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public Task<Plan> SavePlanAsync(PlanEdit edit, CancellationToken ct = default) => SavePlanAsync(edit, null, ct);

    public Task<Plan> SavePlanAsync(PlanEdit edit, Guid? operation, CancellationToken ct) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx);
            RequireWorkoutOwner(db, tx, actor, edit.OwnerId);
            return PlanCommand(db, tx, actor.Person.Id, operation, "plan-save", WireJson.Write(edit),
                () => SavePlanIn(db, tx, edit, actor.Person.Id));
        }, ct);

    private Plan SavePlanIn(SqliteConnection db, SqliteTransaction tx, PlanEdit edit, Guid actor)
    {
        Rules.ValidatePlan(edit.Document, false);
        var versionId = Guid.NewGuid();
        if (edit.Id is null)
            return NewPlan(db, tx, Guid.NewGuid(), versionId, edit.OwnerId, actor, edit.Document, null, Now);

        var previous = PlanIn(db, tx, edit.Id.Value);
        Rules.Require(previous.OwnerId == edit.OwnerId && !previous.Archived, ErrorCode.Forbidden, "PermissionRequired");
        Rules.CheckVersion(previous.Version, edit.Version);
        var version = previous.Version + 1;
        db.Run(tx, "INSERT INTO plan_versions VALUES($id,$plan,$version,$body)",
            ("$id", versionId), ("$plan", previous.Id), ("$version", version), ("$body", WireJson.Write(edit.Document)));
        db.Run(tx, "UPDATE plans SET version=$version WHERE id=$id", ("$version", version), ("$id", previous.Id));
        return PlanIn(db, tx, previous.Id);
    }

    private static T PlanCommand<T>(SqliteConnection db, SqliteTransaction tx, Guid actor, Guid? operation,
        string kind, string input, Func<T> execute) where T : class
    {
        if (operation is not { } id)
            return execute();

        var hash = Hash(input);
        if (Receipt<T>(db, tx, actor, id, kind, hash) is { } saved)
            return saved;
        var result = execute();
        Record(db, tx, actor, id, kind, hash, result);
        return result;
    }

    public Task ArchivePlanAsync(Guid planId, int version, CancellationToken ct = default) =>
        ArchivePlanAsync(planId, version, null, ct);

    public Task ArchivePlanAsync(Guid planId, int version, Guid? operation, CancellationToken ct) =>
        Write((db, tx) =>
        {
            var previous = PlanIn(db, tx, planId);
            var actor = Actor(db, tx);
            RequireWorkoutOwner(db, tx, actor, previous.OwnerId);
            return PlanCommand(db, tx, actor.Person.Id, operation, "plan-archive", $"{planId:D}:{version}", () =>
            {
                Rules.CheckVersion(version, previous.Version);
                db.Run(tx, "UPDATE plans SET archived=1 WHERE id=$id", ("$id", planId));
                return "archived";
            });
        }, ct);

    public Task<AssignedPlan> AssignPlanAsync(Guid planId, Guid versionId, Guid clientId, CancellationToken ct = default) =>
        AssignPlanAsync(planId, versionId, clientId, null, ct);

    public Task<AssignedPlan> AssignPlanAsync(Guid planId, Guid versionId, Guid clientId, Guid? operation, CancellationToken ct) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx);
            var plan = PlanIn(db, tx, planId, versionId);
            RequireWorkoutOwner(db, tx, actor, clientId);
            Rules.Require(plan.OwnerId == actor.Person.Id && clientId != actor.Person.Id && !plan.Archived,
                ErrorCode.Forbidden, "PermissionRequired");
            Rules.ValidatePlan(plan.Document, true);
            var link = CurrentCoach(db, tx, clientId);
            Rules.Require(link?.Trainer.Id == actor.Person.Id, ErrorCode.Revoked, "CoachAccessEnded");
            return PlanCommand(db, tx, actor.Person.Id, operation, "plan-assign", $"{planId:D}:{versionId:D}:{clientId:D}",
                () => AssignPlanIn(db, tx, actor.Person.Id, clientId, plan, link!));
        }, ct);

    private AssignedPlan AssignPlanIn(SqliteConnection db, SqliteTransaction tx, Guid trainer, Guid clientId, Plan plan, CoachLink link)
    {
        db.Run(tx, """
            INSERT INTO plan_assignments(id,coach,trainer,client,plan_id,version_id,assigned_at)
            VALUES($id,$coach,$trainer,$client,$plan,$version,$assigned)
            ON CONFLICT(client,plan_id) DO UPDATE SET coach=excluded.coach,version_id=excluded.version_id,assigned_at=excluded.assigned_at
            """, ("$id", Guid.NewGuid()), ("$coach", link.Id), ("$trainer", trainer), ("$client", clientId),
            ("$plan", plan.Id), ("$version", plan.VersionId), ("$assigned", Now));
        var assignment = db.Rows(tx, "SELECT id,personal_copy FROM plan_assignments WHERE client=$client AND plan_id=$plan",
            r => (Id: r.Id(0), Copy: r.MaybeId(1)), ("$client", clientId), ("$plan", plan.Id)).Single();
        Notify(db, tx, clientId, "plan", plan.Document.Name, "Tréner ti pridelil plán.", link.GymId, assignment.Id);
        return new AssignedPlan(assignment.Id, trainer, clientId, plan, assignment.Copy);
    }

    public Task<Plan> CopyAssignedPlanAsync(Guid assignmentId, CancellationToken ct = default) =>
        CopyAssignedPlanAsync(assignmentId, null, ct);

    public Task<Plan> CopyAssignedPlanAsync(Guid assignmentId, Guid? operation, CancellationToken ct) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx);
            RequireWorkoutOwner(db, tx, actor, actor.Person.Id);
            var original = db.Rows(tx, "SELECT plan_id,version_id,personal_copy FROM plan_assignments WHERE id=$id AND client=$client",
                r => (Plan: r.Id(0), Version: r.Id(1), Copy: r.MaybeId(2)), ("$id", assignmentId),
                ("$client", actor.Person.Id)).SingleOrDefault();
            Rules.Require(original.Plan != Guid.Empty, ErrorCode.NotFound, "PlanNotFound");
            return PlanCommand(db, tx, actor.Person.Id, operation, "plan-copy", assignmentId.ToString("D"), () =>
            {
                if (original.Copy is { } copy)
                    return PlanIn(db, tx, copy);

                var source = PlanIn(db, tx, original.Plan, original.Version);
                var result = NewPlan(db, tx, Guid.NewGuid(), Guid.NewGuid(), actor.Person.Id, actor.Person.Id,
                    source.Document, source.VersionId, Now);
                db.Run(tx, "UPDATE plan_assignments SET personal_copy=$copy WHERE id=$id",
                    ("$copy", result.Id), ("$id", assignmentId));
                return result;
            });
        }, ct);

    public Task<Plan> CreateFromWorkoutAsync(Guid workoutId, CancellationToken ct = default) =>
        CreateFromWorkoutAsync(workoutId, null, ct);

    public Task<Plan> CreateFromWorkoutAsync(Guid workoutId, Guid? operation, CancellationToken ct) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx);
            var workout = WorkoutIn(db, tx, workoutId);
            RequireWorkoutOwner(db, tx, actor, workout.OwnerId);
            return PlanCommand(db, tx, actor.Person.Id, operation, "plan-from-workout", workoutId.ToString("D"), () =>
            {
                var items = workout.Sets.GroupBy(set => (set.ItemId, set.Option)).Select(group =>
                    new PlanItem(Guid.NewGuid(), group.Key.Option, group.Select(set => ExactTarget(set.Option, set.Input)).ToArray(),
                        [], workout.Items.FirstOrDefault(item => item.Id == group.Key.ItemId)?.Superset)).ToArray();
                return NewPlan(db, tx, Guid.NewGuid(), Guid.NewGuid(), workout.OwnerId, actor.Person.Id,
                    new(workout.Name, [new(Guid.NewGuid(), "Tréning", items)]), workout.SourceVersionId, Now);
            });
        }, ct);

    private static SetTarget ExactTarget(OptionSnapshot option, SetInput set)
    {
        static Target? Exact(decimal? value) => value.HasValue ? new(value.Value, value.Value) : null;
        return new(set.Kind, set.Side, Exact(set.Values.Reps), Exact(set.Values.Load / (option.Unit == LoadUnit.Kg ? 1000m : 1)),
            Exact(set.Values.AssistanceGrams / 1000m), Exact(set.Values.DurationMs / 1000m), Exact(set.Values.DistanceMeters / 1000m));
    }

    internal static Plan NewPlan(SqliteConnection db, SqliteTransaction tx, Guid id, Guid versionId,
        Guid owner, Guid author, PlanDocument document, Guid? source, DateTimeOffset createdAt)
    {
        db.Run(tx, "INSERT INTO plans(id,owner,author,source,created_at) VALUES($id,$owner,$author,$source,$created)",
            ("$id", id), ("$owner", owner), ("$author", author), ("$source", source), ("$created", createdAt));
        db.Run(tx, "INSERT INTO plan_versions VALUES($id,$plan,1,$body)", ("$id", versionId),
            ("$plan", id), ("$body", WireJson.Write(document)));
        return new(id, versionId, owner, author, 1, document, false, source);
    }
}
