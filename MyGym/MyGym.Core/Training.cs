namespace MyGym.Core;

public enum MeasurementScheme { ExternalLoad, Bodyweight, Assisted, Duration, Cardio }
public enum LoadUnit { None, Kg, Level }
public enum Side { Both, Left, Right, SharedDumbbells }
// Existing plan versions and training logs store the numeric values.
public enum SetKind { Work = 0, Warmup = 1, Drop = 2, Top = 3, BackOff = 4, Failure = 5 }
public enum Availability { Available, Missing, Unverified }
public enum CatalogScope { Gym, Available, All, Favorites }

public sealed record Exercise(Guid Id, string SourceId, string Name, string Description, string Original,
    string[] Steps, string Muscle, string Movement, string SourceEquipment, MeasurementScheme Scheme,
    Side DefaultSide, bool Curated, string? MediaKey, Guid? OwnerId = null,
    string? TargetGroup = null, string[]? Focus = null);
public sealed record Equipment(Guid Id, Guid GymId, string Name, string Kind, LoadUnit Unit,
    string Settings, bool Archived, int Version, string? ImageKey = null);
public sealed record ExecutionOption(Guid Id, Guid GymId, Guid ExerciseId, string ExerciseName,
    Equipment[] Components, bool Verified, MeasurementScheme Scheme, Side DefaultSide)
{
    public Availability Availability => !Verified ? Availability.Unverified :
        Components.Any(component => component.Archived) ? Availability.Missing : Availability.Available;
    public LoadUnit Unit => Components.FirstOrDefault(component => component.Unit != LoadUnit.None)?.Unit
        ?? LoadUnit.None;
    public string EquipmentName => string.Join(" + ", Components.Select(component => component.Name));
}

public sealed record CatalogQuery(Guid GymId, string Search = "", string? Muscle = null,
    CatalogScope Scope = CatalogScope.Gym, Availability? Availability = null, int Offset = 0, int Limit = 50,
    bool? Cardio = null, Guid? EquipmentId = null, bool OwnOnly = false, bool Descending = false,
    string? TargetGroup = null, string? Focus = null);
public sealed record CatalogItem(Exercise Exercise, Availability Availability, bool Favorite);
public sealed record ExerciseDetail(Exercise Exercise, ExecutionOption[] Options, bool Favorite);
public sealed record EquipmentEdit(Guid? Id, Guid GymId, string Name, string Kind,
    LoadUnit Unit, string Settings, bool Archived, int Version);

public sealed record Target(decimal Min, decimal Max)
{
    public decimal? Exact => Min == Max ? Min : null;
}

public sealed record SetTarget(SetKind Kind, Side Side, Target? Reps = null, Target? Load = null,
    Target? Assistance = null, Target? Seconds = null, Target? Kilometers = null, int? RestSeconds = null,
    int? IntermediateRestSeconds = null, string? Note = null, int? RpeHalfPoints = null,
    Measurements[]? DropParts = null);
public sealed record OptionSnapshot(Guid ExerciseId, Guid OptionId, string Name, string Equipment, LoadUnit Unit,
    MeasurementScheme Scheme, Side DefaultSide, Guid? GymId = null);
public sealed record PlanAlternative(OptionSnapshot Option, SetTarget[] Targets);
public sealed record PlanItem(Guid Id, OptionSnapshot Option, SetTarget[] Targets,
    PlanAlternative[] Alternatives, string? Superset, string? Note = null, int? DefaultRestSeconds = null)
{
    public SetTarget[] WorkoutTargets() => DefaultRestSeconds is null ? Targets :
        Targets.Select(t => t.RestSeconds.HasValue ? t : t with { RestSeconds = DefaultRestSeconds }).ToArray();
}
public sealed record PlanDay(Guid Id, string Name, PlanItem[] Items);
public sealed record PlanDocument(string Name, PlanDay[] Days);
public sealed record Plan(Guid Id, Guid VersionId, Guid OwnerId, Guid AuthorId, int Version,
    PlanDocument Document, bool Archived, Guid? SourceVersionId);
public sealed record PlanEdit(Guid? Id, int Version, Guid OwnerId, PlanDocument Document);
public sealed record AssignedPlan(Guid Id, Guid TrainerId, Guid ClientId, Plan Plan, Guid? PersonalCopyId);
public sealed record PlanList(Plan[] Own, AssignedPlan[] Assigned);
public sealed record PlanLastWorkout(Guid PlanId, DateOnly PerformedOn);
public sealed record PlanOverview(PlanList Plans, PlanLastWorkout[] LastWorkouts,
    Guid? RecommendedOwnPlanId, Guid? RecommendedAssignmentId, bool HasActiveAssignments);

public sealed record Measurements(int? Reps = null, int? Load = null, int? AssistanceGrams = null,
    long? DurationMs = null, long? DistanceMeters = null, decimal? InclinePercent = null, decimal? ResistanceLevel = null);
public sealed record SetInput(Measurements Values, SetKind Kind, Side Side, int? RpeHalfPoints = null,
    string? Note = null, Measurements[]? DropParts = null);
public sealed record PerformedSet(Guid Id, Guid ItemId, Guid OriginalExerciseId, OptionSnapshot Option,
    int Ordinal, SetInput Input);
public sealed record WorkoutItem(Guid Id, Guid OriginalExerciseId, OptionSnapshot Option, SetTarget[] Targets,
    PlanAlternative[] Alternatives, string? Superset, bool Skipped = false,
    OptionSnapshot? OriginalOption = null, SetTarget[]? OriginalTargets = null);
public sealed record OpenSet(Guid Id, Guid ItemId, int Ordinal, SetInput Input);
public sealed record IntervalState(long AccumulatedMs, DateTimeOffset? RunningSince, bool Stopped);
public sealed record WorkoutDraft(Guid Id, Guid ActorId, Guid OwnerId, Guid GymId, string GymName, string
    TimeZoneId, string Name, DateOnly PerformedOn, DateTimeOffset? StartedAt, Guid? SourceVersionId,
    WorkoutItem[] Items, PerformedSet[] Sets, OpenSet? Open, PerformedSet? Removed, IntervalState Timer,
    DateTimeOffset? RestUntil, string? Note, int Revision, FinishIntent? Finish, long? RestDurationMs = null);
public sealed record Workout(Guid Id, Guid ActorId, Guid OwnerId, Guid GymId, string GymName,
    string TimeZoneId, string Name, DateOnly PerformedOn, DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt, Guid? SourceVersionId, WorkoutItem[] Items, PerformedSet[] Sets,
    string? Note, int Version);
public sealed record FinishIntent(Guid OperationId, Guid DraftId, int DraftRevision, DateTimeOffset FrozenEnd,
    Guid? TargetGymId, Workout? Workout, bool Submitted);
public sealed record HistoryQuery(Guid OwnerId, Guid? GymId = null, Guid? ExerciseId = null,
    Guid? OptionId = null, DateOnly? From = null, DateOnly? To = null, int Offset = 0, int Limit = 100);
public sealed record WorkoutRevision(Guid WorkoutId, Guid SetId, SetInput Input, string Reason, int Version);
public sealed record AuditEntry(Guid ActorId, string ActorName, int Version, string Reason, DateTimeOffset When);
public sealed record WorkoutDetail(Workout Workout, AuditEntry[] Revisions, string? AuthorName = null,
    string? OwnerName = null);
