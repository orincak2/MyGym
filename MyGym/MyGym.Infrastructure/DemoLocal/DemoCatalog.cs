using System.Globalization;
using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    private const string EquipmentQuery = "SELECT id,gym,name,kind,unit,settings,archived,version FROM equipment";

    private static Equipment EquipmentAt(SqliteDataReader r) =>
        new(r.Id(0), r.Id(1), r.Text(2), r.Text(3), (LoadUnit)r.Int(4), r.Text(5), r.Bool(6), r.Int(7));

    private static Equipment EquipmentIn(SqliteConnection db, SqliteTransaction tx, Guid id) =>
        db.Rows(tx, EquipmentQuery + " WHERE id=$id", EquipmentAt, ("$id", id)).SingleOrDefault() ??
        throw new GymException(ErrorCode.NotFound, "EquipmentNotFound");

    public Task<Equipment[]> GetEquipmentAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequireAccess(db, tx, gymId, Actor(db, tx).Person.Id);
            return db.Rows(tx, EquipmentQuery + " WHERE gym=$gym AND archived=0 ORDER BY name,id",
                EquipmentAt, ("$gym", gymId));
        }, ct);

    // Both endpoints use the same actor, search, favourite and gym constraints.
    // Read all setups at once instead of a detail request per exercise.
    private IEnumerable<(Exercise Exercise, bool Favorite, CatalogFilterRow Row)> CatalogRows(
        SqliteConnection db, SqliteTransaction tx, CatalogQuery query)
    {
        var actor = Actor(db, tx).Person.Id;
        RequireAccess(db, tx, query.GymId, actor);
        var setups = db.Rows(tx, """
            SELECT o.exercise,o.id,o.verified,c.equipment,p.archived
            FROM options o
            LEFT JOIN components c ON c.option_id=o.id
            LEFT JOIN equipment p ON p.id=c.equipment AND p.gym=o.gym
            WHERE o.gym=$gym
            """, r => (Exercise: r.Id(0), Option: r.Id(1), Verified: r.Bool(2), Component: r.MaybeId(3),
                Missing: !r.IsDBNull(3) && (r.IsDBNull(4) || r.Bool(4))), ("$gym", query.GymId))
            .GroupBy(r => (r.Exercise, r.Option, r.Verified))
            .ToLookup(g => g.Key.Exercise, g => new CatalogSetup(
                !g.Key.Verified ? Availability.Unverified : g.Any(r => r.Missing) ? Availability.Missing : Availability.Available,
                g.Where(r => r.Component.HasValue).Select(r => r.Component!.Value).ToArray()));

        var records = db.Rows(tx, """
            SELECT e.body,f.exercise IS NOT NULL
            FROM exercises e
            LEFT JOIN exercise_favorites f ON f.exercise=e.id AND f.user_id=$actor
            LEFT JOIN gym_selection s ON s.gym=$gym AND s.exercise=e.id
            WHERE (e.owner IS NULL OR e.owner=$actor) AND ($muscle IS NULL OR e.muscle=$muscle)
                AND ($curated=0 OR s.exercise IS NOT NULL OR e.owner=$actor)
                AND ($favorites=0 OR f.exercise IS NOT NULL)
                AND ($own=0 OR e.owner=$actor)
            """, r => (Exercise: WireJson.Read<Exercise>(r.Text(0)), Favorite: r.Bool(1)),
            ("$actor", actor), ("$gym", query.GymId), ("$muscle", query.Muscle),
            ("$curated", query.Scope == CatalogScope.Gym), ("$favorites", query.Scope == CatalogScope.Favorites),
            ("$own", query.OwnOnly));
        var compare = CultureInfo.GetCultureInfo("sk-SK").CompareInfo;
        var search = query.Search.Trim();
        foreach (var (exercise, favorite) in records)
            if (compare.IndexOf(exercise.Name, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
                yield return (exercise, favorite, CatalogFilterRow.From(exercise, setups[exercise.Id].ToArray()));
    }

    public Task<CatalogFilterData> GetCatalogFiltersAsync(Guid gymId, string search, bool favoritesOnly,
        CancellationToken ct = default) => Read((db, tx) =>
    {
        var query = new CatalogQuery(gymId, search, Scope: favoritesOnly ? CatalogScope.Favorites : CatalogScope.All);
        var rows = CatalogRows(db, tx, query).Select(r => r.Row).ToArray();
        var equipment = db.Rows(tx, "SELECT id,name FROM equipment WHERE gym=$gym AND archived=0 ORDER BY name,id",
            r => new CatalogFilterEquipment(r.Id(0), r.Text(1), DemoSeed.EquipmentImage(r.Id(0))), ("$gym", gymId));
        return new CatalogFilterData(rows, equipment);
    }, ct);

    public Task<CatalogItem[]> SearchExercisesAsync(CatalogQuery query, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var selection = new CatalogSelection(query.Cardio, query.TargetGroup, query.Focus, query.EquipmentId,
                query.Scope == CatalogScope.Available || query.Availability == Availability.Available);
            var items = new List<CatalogItem>();
            foreach (var (exercise, favorite, row) in CatalogRows(db, tx, query))
                if (row.Match(selection) is Availability state && (query.Availability is null || query.Availability == state))
                    items.Add(new(exercise, state, favorite));

            var order = StringComparer.Create(CultureInfo.GetCultureInfo("sk-SK"), true);
            var ordered = query.Descending ? items.OrderByDescending(item => item.Exercise.Name, order) :
                items.OrderBy(item => item.Exercise.Name, order);
            return ordered.ThenBy(item => item.Exercise.Id)
                .Skip(Math.Max(0, query.Offset)).Take(Math.Clamp(query.Limit, 1, 100)).ToArray();
        }, ct);

    public Task<ExerciseDetail> GetExerciseAsync(Guid gymId, Guid exerciseId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            RequireAccess(db, tx, gymId, actor);
            var exercise = ExerciseIn(db, tx, exerciseId, actor);
            var favorite = db.Count(tx, "SELECT count(*) FROM exercise_favorites WHERE user_id=$user AND exercise=$exercise",
                ("$user", actor), ("$exercise", exerciseId)) == 1;
            return new ExerciseDetail(exercise, OptionsIn(db, tx, gymId, exercise), favorite);
        }, ct);

    public Task<ExecutionOption[]> GetAlternativesAsync(Guid gymId, Guid exerciseId, Guid optionId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            RequireAccess(db, tx, gymId, actor);
            var origin = ExerciseIn(db, tx, exerciseId, actor);
            var exercises = db.Rows(tx, """
                SELECT body FROM exercises e WHERE (owner IS NULL OR owner=$actor) AND e.muscle=$muscle
                    AND EXISTS(SELECT 1 FROM options WHERE gym=$gym AND exercise=e.id AND verified=1)
                ORDER BY (movement=$movement) DESC,name,id
                """, r => WireJson.Read<Exercise>(r.Text(0)), ("$actor", actor), ("$muscle", origin.Muscle),
                ("$gym", gymId), ("$movement", origin.Movement));
            return exercises.Where(e => e.Scheme == origin.Scheme)
                .SelectMany(e => OptionsIn(db, tx, gymId, e)).Where(option => option.Id != optionId &&
                    option.Availability == Availability.Available).Take(2).ToArray();
        }, ct);

    public Task SetExerciseFavoriteAsync(Guid gymId, Guid exerciseId, bool favorite, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            RequireAccess(db, tx, gymId, actor);
            _ = ExerciseIn(db, tx, exerciseId, actor);
            return db.Run(tx, favorite ? "INSERT OR IGNORE INTO exercise_favorites VALUES($user,$exercise)" :
                "DELETE FROM exercise_favorites WHERE user_id=$user AND exercise=$exercise",
                ("$user", actor), ("$exercise", exerciseId));
        }, ct);

    public Task<Exercise> CreatePersonalExerciseAsync(Guid gymId, string name, string instructions,
        string muscle, MeasurementScheme scheme, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            RequireAccess(db, tx, gymId, actor);
            Rules.Require(!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(instructions) &&
                !string.IsNullOrWhiteSpace(muscle) && Enum.IsDefined(scheme), ErrorCode.Validation, "InvalidExercise");
            var exercise = new Exercise(Guid.NewGuid(), "", name.Trim(), instructions.Trim(), "", [instructions.Trim()],
                muscle.Trim(), "Vlastný", "", scheme, Side.Both, false, null, actor);
            InsertExercise(db, tx, exercise);
            if (scheme is MeasurementScheme.Bodyweight or MeasurementScheme.Duration)
                InsertOption(db, tx, Guid.NewGuid(), gymId, exercise.Id, [], true);
            return exercise;
        }, ct);

    public Task<Equipment> SaveEquipmentAsync(EquipmentEdit edit, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            RequirePermission(db, tx, edit.GymId, Permission.CatalogManage);
            Rules.Require(!string.IsNullOrWhiteSpace(edit.Name) && !string.IsNullOrWhiteSpace(edit.Kind) &&
                Enum.IsDefined(edit.Unit), ErrorCode.Validation, "InvalidEquipment");
            var id = edit.Id ?? Guid.NewGuid();
            var current = edit.Id.HasValue ? EquipmentIn(db, tx, id) : null;
            if (current is not null)
            {
                Rules.Require(current.GymId == edit.GymId, ErrorCode.Forbidden, "PermissionRequired");
                Rules.CheckVersion(edit.Version, current.Version);
            }
            db.Run(tx, """
                INSERT INTO equipment VALUES($id,$gym,$name,$kind,$unit,$settings,$archived,1)
                ON CONFLICT(id) DO UPDATE SET name=excluded.name,kind=excluded.kind,unit=excluded.unit,
                    settings=excluded.settings,archived=excluded.archived,version=equipment.version+1
                """, ("$id", id), ("$gym", edit.GymId), ("$name", edit.Name.Trim()), ("$kind", edit.Kind.Trim()),
                ("$unit", edit.Unit), ("$settings", edit.Settings.Trim()), ("$archived", edit.Archived));
            if (current is not null && (current.Unit != edit.Unit || current.Kind != edit.Kind))
                db.Run(tx, "UPDATE options SET verified=0 WHERE id IN(SELECT option_id FROM components WHERE equipment=$id)",
                    ("$id", id));
            return EquipmentIn(db, tx, id);
        }, ct);

    public Task<ExecutionOption> SaveCompatibilityAsync(Guid gymId, Guid exerciseId, Guid[] equipmentIds,
        bool verified, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.CatalogManage);
            var exercise = ExerciseIn(db, tx, exerciseId, null);
            var components = equipmentIds.Distinct().Select(id => EquipmentIn(db, tx, id)).ToArray();
            Rules.Require(components.Length == equipmentIds.Length &&
                components.All(p => p.GymId == gymId && !p.Archived) &&
                (components.Length > 0 || exercise.SourceEquipment == "body weight") &&
                (exercise.Scheme != MeasurementScheme.ExternalLoad || components.Any(p => p.Unit != LoadUnit.None)),
                ErrorCode.Validation, "InvalidEquipment");
            var id = InsertOption(db, tx, Guid.NewGuid(), gymId, exerciseId, equipmentIds, verified);
            return new ExecutionOption(id, gymId, exerciseId, exercise.Name, components, verified, exercise.Scheme, exercise.DefaultSide);
        }, ct);

    public Task SetGymSelectionAsync(Guid gymId, Guid exerciseId, bool selected, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.CatalogManage);
            _ = ExerciseIn(db, tx, exerciseId, null);
            return db.Run(tx, selected ? "INSERT OR IGNORE INTO gym_selection VALUES($gym,$exercise)" :
                "DELETE FROM gym_selection WHERE gym=$gym AND exercise=$exercise", ("$gym", gymId), ("$exercise", exerciseId));
        }, ct);

    internal static Exercise ExerciseIn(SqliteConnection db, SqliteTransaction tx, Guid id, Guid? actor) =>
        db.Rows(tx, "SELECT body FROM exercises WHERE id=$id AND (owner IS NULL OR owner=$actor)",
            r => WireJson.Read<Exercise>(r.Text(0)), ("$id", id), ("$actor", actor)).SingleOrDefault() ??
        throw new GymException(ErrorCode.NotFound, "ExerciseNotFound");

    internal static ExecutionOption[] OptionsIn(SqliteConnection db, SqliteTransaction tx, Guid gym, Exercise exercise)
    {
        var options = db.Rows(tx, "SELECT id,verified FROM options WHERE gym=$gym AND exercise=$ex ORDER BY verified DESC,id",
            r => (Id: r.Id(0), Verified: r.Bool(1)), ("$gym", gym), ("$ex", exercise.Id));
        return options.Select(option =>
        {
            var components = db.Rows(tx, """
                SELECT e.id,e.gym,e.name,e.kind,e.unit,e.settings,e.archived,e.version
                FROM components c JOIN equipment e ON e.id=c.equipment WHERE c.option_id=$id ORDER BY c.position
                """, EquipmentAt, ("$id", option.Id));
            return new ExecutionOption(option.Id, gym, exercise.Id, exercise.Name, components, option.Verified,
                exercise.Scheme, exercise.DefaultSide);
        }).ToArray();
    }

    internal static void InsertExercise(SqliteConnection db, SqliteTransaction tx, Exercise exercise) =>
        db.Run(tx, "INSERT OR IGNORE INTO exercises VALUES($id,$source,$name,$muscle,$movement,$owner,$body)",
            ("$id", exercise.Id), ("$source", exercise.SourceId.Length == 0 ? null : exercise.SourceId),
            ("$name", exercise.Name), ("$muscle", exercise.Muscle), ("$movement", exercise.Movement),
            ("$owner", exercise.OwnerId), ("$body", WireJson.Write(exercise)));

    internal static Guid InsertOption(SqliteConnection db, SqliteTransaction tx, Guid id,
        Guid gym, Guid exercise, Guid[] components, bool verified)
    {
        var signature = string.Join(",", components.Order());
        db.Run(tx, """
            INSERT INTO options VALUES($id,$gym,$exercise,$signature,$verified)
            ON CONFLICT(gym,exercise,signature) DO UPDATE SET verified=excluded.verified
            """, ("$id", id), ("$gym", gym), ("$exercise", exercise), ("$signature", signature), ("$verified", verified));
        var actual = db.Rows(tx, "SELECT id FROM options WHERE gym=$gym AND exercise=$exercise AND signature=$signature",
            r => r.Id(0), ("$gym", gym), ("$exercise", exercise), ("$signature", signature)).Single();
        if (actual == id)
        {
            for (var i = 0; i < components.Length; i++)
                db.Run(tx, "INSERT INTO components VALUES($id,$equipment,$position)", ("$id", id),
                    ("$equipment", components[i]), ("$position", i));
        }
        return actual;
    }
}
