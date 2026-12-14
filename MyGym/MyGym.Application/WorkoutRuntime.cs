using MyGym.Core;

namespace MyGym.Application;

public sealed class WorkoutRuntime(IWorkoutDraftStore store, IWorkoutService workouts,
    IGymContextService gyms, IIdentityService identity, TimeProvider time)
{
    private readonly SemaphoreSlim _finishGate = new(1);
    private readonly Lock _intervalGate = new();
    private readonly Dictionary<Guid, (DateTimeOffset Started, long Timestamp)> _intervals = [];
    private readonly Dictionary<Guid, (DateTimeOffset Deadline, long Timestamp)> _rests = [];

    public async Task<WorkoutDraft> StartAsync(Guid owner, Gym gym, string name, Plan? plan = null,
        Guid? dayId = null, DateOnly? performedOn = null, IReadOnlyDictionary<Guid, Guid>? selectedAlternatives = null,
        CancellationToken ct = default)
    {
        await workouts.AuthorizeWorkoutAsync(owner, gym.Id, ct);
        var session = await identity.GetSessionAsync(ct) ?? throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
        if (await store.GetAsync(owner, ct) is { } existing)
            return existing;

        var now = time.GetUtcNow();
        var today = Rules.LocalDate(now, gym.TimeZoneId);
        Rules.Require(performedOn is null || performedOn <= today, ErrorCode.Validation, "InvalidDate");
        var day = plan?.Document.Days.SingleOrDefault(item => item.Id == dayId);
        Rules.Require(plan is null || day is not null, ErrorCode.Validation, "InvalidDay");
        var items = day?.Items.Select(item =>
        {
            var targets = item.WorkoutTargets();
            var original = new WorkoutItem(item.Id, item.Option.ExerciseId, item.Option, targets,
                item.Alternatives, item.Superset, OriginalOption: item.Option, OriginalTargets: targets);
            if (selectedAlternatives is null || !selectedAlternatives.TryGetValue(item.Id, out var optionId))
                return original;
            var choice = item.Alternatives.FirstOrDefault(alt => alt.Option.OptionId == optionId)
                ?? throw new GymException(ErrorCode.Validation, "InvalidAlternatives");
            Rules.Require(choice.Option.GymId is null || choice.Option.GymId == gym.Id,
                ErrorCode.Validation, "ChooseLocalEquipment");
            return original with { Option = choice.Option, Targets = choice.Targets };
        }).ToArray() ?? [];
        var draft = new WorkoutDraft(Guid.NewGuid(), session.Person.Id, owner, gym.Id, gym.Name,
            gym.TimeZoneId, string.IsNullOrWhiteSpace(name) ? "Tréning" : name.Trim(),
            performedOn ?? today, performedOn.HasValue ? null : now, plan?.VersionId,
            items, [], null, null, new(0, null, false), null, null, 1, null);
        await store.SaveAsync(draft, null, ct);
        return draft;
    }

    public Task<WorkoutDraft?> ResumeAsync(Guid owner, CancellationToken ct = default) => store.GetAsync(owner, ct);

    public Task<WorkoutDraft> AddExerciseAsync(WorkoutDraft draft, OptionSnapshot option, CancellationToken ct = default)
    {
        CheckEquipmentGym(draft, option);
        return SaveEditAsync(draft, draft with
        {
            Items = [.. draft.Items, new(Guid.NewGuid(), option.ExerciseId, option, [], [], null, OriginalOption: option)]
        }, ct);
    }

    public Task<WorkoutDraft> MoveExerciseAsync(WorkoutDraft draft, Guid itemId, int destination, CancellationToken ct = default)
    {
        var items = draft.Items.ToList();
        var item = FindItem(draft, itemId);
        Rules.Require(destination >= 0 && destination < items.Count, ErrorCode.Validation, "InvalidOrder");
        items.Remove(item);
        items.Insert(destination, item);
        return SaveEditAsync(draft, draft with { Items = [.. items] }, ct);
    }

    public Task<WorkoutDraft> SkipExerciseAsync(WorkoutDraft draft, Guid itemId, bool skipped, CancellationToken ct = default)
    {
        _ = FindItem(draft, itemId);
        var changed = draft with { Items = draft.Items.Select(item => item.Id == itemId ? item with { Skipped = skipped } : item).ToArray() };
        if (skipped && draft.Open?.ItemId == itemId)
            changed = changed with { Open = null, Timer = new(0, null, false) };
        return SaveEditAsync(draft, changed, ct);
    }

    public Task<WorkoutDraft> ChangeOptionAsync(WorkoutDraft draft, Guid itemId, OptionSnapshot option, CancellationToken ct = default)
    {
        CheckEquipmentGym(draft, option);
        var item = FindItem(draft, itemId);
        var alternative = item.Alternatives.FirstOrDefault(alt => alt.Option.OptionId == option.OptionId);
        Rules.Require(item.OriginalTargets is not { Length: > 0 } || item.OriginalExerciseId == option.ExerciseId ||
            item.Option.ExerciseId == option.ExerciseId || alternative is not null,
            ErrorCode.Validation, "InvalidAlternatives");
        var previous = item.OriginalExerciseId == option.ExerciseId ? item.OriginalOption ?? item.Option : item.Option;
        var prescription = item.OriginalExerciseId == option.ExerciseId ? item.OriginalTargets ?? item.Targets : item.Targets;
        var targets = alternative?.Targets ?? (previous.Scheme == option.Scheme && previous.Unit == option.Unit
            ? prescription : []);
        var items = draft.Items.Select(i => i.Id == itemId ? item with { Option = option, Targets = targets } : i).ToArray();
        return SaveEditAsync(draft, draft with { Items = items,
            Open = draft.Open?.ItemId == itemId ? null : draft.Open, Timer = new(0, null, false) }, ct);
    }

    public async Task<WorkoutDraft> OpenSetAsync(WorkoutDraft draft, Guid itemId, CancellationToken ct = default)
    {
        EnsureEditable(draft);
        var item = FindItem(draft, itemId);
        Rules.Require(!item.Skipped, ErrorCode.Validation, "ExerciseSkipped");
        CheckEquipmentGym(draft, item.Option);
        if (draft.Open?.ItemId == itemId)
            return draft;

        var recorded = draft.Sets.Where(set => set.ItemId == itemId).ToArray();
        var ordinal = recorded.Select(set => set.Ordinal).DefaultIfEmpty().Max() + 1;
        var target = item.Targets.ElementAtOrDefault(ordinal - 1);
        var side = target?.Side ?? item.Option.DefaultSide;
        var kind = target?.Kind ?? SetKind.Work;
        var extra = target is null && recorded.LastOrDefault(set => Compatible(set, item.Option, side, kind)) is { } previous
            ? previous.Input.Values : null;
        var historical = extra ?? await PriorValuesAsync(draft, item.Option, side, kind, ordinal, ct);
        var values = ResolvePrefill(item.Option.Unit, target, historical);
        return await SaveEditAsync(draft, draft with
        {
            Open = new(Guid.NewGuid(), itemId, ordinal, new(values, kind, side, DropParts: target?.DropParts)),
            Timer = new(0, null, false)
        }, ct);
    }

    public Task<WorkoutDraft> UpdateOpenSetAsync(WorkoutDraft draft, SetInput input, CancellationToken ct = default) =>
        SaveEditAsync(draft, draft with { Open = RequireOpen(draft) with { Input = input } }, ct);

    public Task<WorkoutDraft> DiscardOpenSetAsync(WorkoutDraft draft, CancellationToken ct = default) =>
        SaveEditAsync(draft, draft with { Open = null, Timer = new(0, null, false) }, ct);

    public Task<WorkoutDraft> SetNoteAsync(WorkoutDraft draft, string? note, CancellationToken ct = default) =>
        SaveEditAsync(draft, draft with { Note = note }, ct);

    public Task<WorkoutDraft> SetSummaryNoteAsync(WorkoutDraft draft, string? note, CancellationToken ct = default)
    {
        var finish = draft.Finish;
        Rules.Require(finish is { Submitted: false }, ErrorCode.OperationPending, "OperationPending");
        var clean = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return SaveAsync(draft, draft with
        {
            Note = clean,
            Finish = finish! with { DraftRevision = draft.Revision + 1,
                Workout = finish.Workout is { } workout ? workout with { Note = clean } : null }
        }, ct);
    }

    public Task<WorkoutDraft> ConfirmAsync(WorkoutDraft draft, SetInput input, int personalRestSeconds, CancellationToken ct = default)
    {
        var open = RequireOpen(draft);
        var item = FindItem(draft, open.ItemId);
        CheckEquipmentGym(draft, item.Option);
        Rules.Require(draft.Timer.RunningSince is null, ErrorCode.Validation, "StopExerciseTimer");
        Rules.ValidateSet(item.Option, input);
        var target = item.Targets.ElementAtOrDefault(open.Ordinal - 1);
        var following = draft.Items.SkipWhile(i => i.Id != item.Id).Skip(1).Where(i => !i.Skipped);
        var groupEnds = item.Superset is null || !following.Any(i => i.Superset == item.Superset &&
            (i.Targets.Length == 0 || i.Targets.Length >= open.Ordinal) &&
            !draft.Sets.Any(s => s.ItemId == i.Id && s.Ordinal == open.Ordinal));
        // A saved interval follows its exercise if the user later reorders the plan.
        // At the end of the last planned exercise there is no transition to time.
        var endOfPlan = draft.SourceVersionId.HasValue && target is not null &&
            open.Ordinal == item.Targets.Length && !following.Any();
        var rest = endOfPlan ? 0 : groupEnds ? target?.RestSeconds ?? personalRestSeconds : target?.IntermediateRestSeconds ?? 0;
        var set = new PerformedSet(open.Id, item.Id, item.OriginalExerciseId, item.Option, open.Ordinal, input);
        return SaveEditAsync(draft, WithRest(draft with
        {
            Open = null,
            Sets = [.. draft.Sets, set],
            Timer = new(0, null, false)
        }, rest), ct);
    }

    public Task<WorkoutDraft> EditSetAsync(WorkoutDraft draft, Guid setId, SetInput input, CancellationToken ct = default)
    {
        var set = FindSet(draft, setId);
        Rules.ValidateSet(set.Option, input);
        return SaveEditAsync(draft, draft with { Sets = draft.Sets.Select(value => value.Id == setId ? value with { Input = input } : value).ToArray() }, ct);
    }

    public Task<WorkoutDraft> RemoveSetAsync(WorkoutDraft draft, Guid setId, CancellationToken ct = default) =>
        SaveEditAsync(draft, draft with { Removed = FindSet(draft, setId), Sets = draft.Sets.Where(s => s.Id != setId).ToArray() }, ct);

    public Task<WorkoutDraft> UndoRemoveAsync(WorkoutDraft draft, CancellationToken ct = default)
    {
        var removed = draft.Removed ?? throw new GymException(ErrorCode.Validation, "NoRemovedSet");
        Rules.Require(!draft.Sets.Any(s => s.ItemId == removed.ItemId && s.Ordinal == removed.Ordinal),
            ErrorCode.Conflict, "SetPositionTaken");
        return SaveEditAsync(draft, draft with { Removed = null, Sets = [.. draft.Sets, removed] }, ct);
    }

    public Task<WorkoutDraft> AdjustRestAsync(WorkoutDraft draft, int seconds, CancellationToken ct = default) =>
        SaveEditAsync(draft, WithRest(draft, seconds), ct);

    private WorkoutDraft WithRest(WorkoutDraft draft, int seconds)
    {
        Rules.Require(seconds is >= 0 and <= 7200, ErrorCode.Validation, "InvalidTime");
        var deadline = seconds > 0 ? time.GetUtcNow().AddSeconds(seconds) : (DateTimeOffset?)null;
        lock (_intervalGate)
        {
            if (deadline.HasValue)
                _rests[draft.Id] = (deadline.Value, time.GetTimestamp());
            else
                _rests.Remove(draft.Id);
        }
        return draft with { RestUntil = deadline, RestDurationMs = seconds * 1000L };
    }

    public long RestRemainingMilliseconds(WorkoutDraft draft)
    {
        if (draft.RestUntil is not { } deadline)
            return 0;
        var duration = draft.RestDurationMs ?? 7_200_000L;
        lock (_intervalGate)
        {
            if (_rests.TryGetValue(draft.Id, out var rest) && rest.Deadline == deadline)
                return Math.Clamp(duration - (long)time.GetElapsedTime(rest.Timestamp).TotalMilliseconds, 0, duration);
        }
        return Math.Clamp((long)(deadline - time.GetUtcNow()).TotalMilliseconds, 0, duration);
    }

    public Task<WorkoutDraft> RunIntervalAsync(WorkoutDraft draft, CancellationToken ct = default)
    {
        var open = RequireOpen(draft);
        var item = FindItem(draft, open.ItemId);
        Rules.Require(item.Option.Scheme is MeasurementScheme.Cardio or MeasurementScheme.Duration &&
            draft.Timer.RunningSince is null && !draft.Timer.Stopped, ErrorCode.Validation, "InvalidTimerState");
        var timestamp = time.GetUtcNow();
        lock (_intervalGate)
            _intervals[draft.Id] = (timestamp, time.GetTimestamp());
        return SaveEditAsync(draft, draft with { Timer = draft.Timer with { RunningSince = timestamp } }, ct);
    }

    public Task<WorkoutDraft> PauseOrStopIntervalAsync(WorkoutDraft draft, bool stop, CancellationToken ct = default)
    {
        var open = RequireOpen(draft);
        var total = IntervalMilliseconds(draft);
        return SaveEditAsync(draft, draft with
        {
            Timer = new(total, null, stop),
            Open = stop ? open with { Input = open.Input with { Values = open.Input.Values with { DurationMs = total } } } : open
        }, ct);
    }

    public long IntervalMilliseconds(WorkoutDraft draft)
    {
        if (draft.Timer.RunningSince is not { } runningSince)
            return draft.Timer.AccumulatedMs;

        TimeSpan elapsed;
        lock (_intervalGate)
        {
            elapsed = _intervals.TryGetValue(draft.Id, out var interval) && interval.Started == runningSince
                ? time.GetElapsedTime(interval.Timestamp)
                : time.GetUtcNow() - runningSince;
        }
        Rules.Require(elapsed >= TimeSpan.Zero && elapsed <= TimeSpan.FromHours(24), ErrorCode.Validation, "CorrectTimer");
        return draft.Timer.AccumulatedMs + (long)elapsed.TotalMilliseconds;
    }

    public async Task<WorkoutDraft> FreezeAsync(WorkoutDraft draft, Guid? targetGym, CancellationToken ct = default)
    {
        if (draft.Finish is { } existing)
        {
            Rules.Require(existing.TargetGymId == targetGym, ErrorCode.OperationPending, "OperationPending");
            return draft;
        }

        var end = time.GetUtcNow();
        Rules.Require(draft.StartedAt is null || end >= draft.StartedAt, ErrorCode.Validation, "CorrectTimer");
        var result = draft.Sets.Length == 0 ? null : new Workout(draft.Id, draft.ActorId, draft.OwnerId, draft.GymId,
            draft.GymName, draft.TimeZoneId, draft.Name, draft.PerformedOn, draft.StartedAt,
            draft.StartedAt is null ? null : end, draft.SourceVersionId, draft.Items, draft.Sets, draft.Note, 1);
        var interval = IntervalMilliseconds(draft);
        var updated = draft with
        {
            Finish = new(Guid.NewGuid(), draft.Id, draft.Revision + 1, end, targetGym, result, false),
            Timer = new(interval, null, draft.Timer.Stopped), RestUntil = null, RestDurationMs = null
        };
        return await SaveAsync(draft, updated, ct);
    }

    public Task<WorkoutDraft> ContinueAsync(WorkoutDraft draft, CancellationToken ct = default)
    {
        Rules.Require(draft.Finish?.Submitted != true, ErrorCode.OperationPending, "OperationPending");
        return SaveAsync(draft, draft with { Finish = null }, ct);
    }

    public async Task<SwitchReceipt> FinishAsync(WorkoutDraft draft, Guid? targetGym = null, CancellationToken ct = default)
    {
        await _finishGate.WaitAsync(ct);
        try
        {
            var current = await store.GetAsync(draft.OwnerId, ct);
            if (current is null && draft.Finish is { } previous)
                return await gyms.FindOperationAsync(previous.OperationId, ct) ??
                    throw new GymException(ErrorCode.OperationPending, "OperationPending");
            Rules.Require(current?.Id == draft.Id, ErrorCode.Conflict, "DraftChanged");
            var frozen = await FreezeAsync(current!, targetGym, ct);
            var intent = frozen.Finish!;
            if (intent.Submitted && await gyms.FindOperationAsync(intent.OperationId, ct) is { } receipt)
            {
                await store.RemoveAsync(frozen.Id, frozen.Revision, ct);
                return receipt;
            }

            if (!intent.Submitted)
                frozen = await SaveAsync(frozen, frozen with { Finish = intent with { Submitted = true } }, ct);

            SwitchReceipt outcome;
            try
            {
                outcome = await gyms.SwitchAsync(new(intent.OperationId, targetGym ?? draft.GymId, intent with { Submitted = true }), ct);
            }
            catch (GymException error) when (error.Code is ErrorCode.StorageFailure or ErrorCode.Forbidden or
                ErrorCode.Revoked or ErrorCode.Validation or ErrorCode.Conflict or ErrorCode.NotConfigured)
            {
                await SaveAsync(frozen, frozen with { Finish = intent with { Submitted = false } }, CancellationToken.None);
                throw;
            }
            await store.RemoveAsync(frozen.Id, frozen.Revision, ct);
            lock (_intervalGate)
            {
                _intervals.Remove(frozen.Id);
                _rests.Remove(frozen.Id);
            }
            return outcome;
        }
        finally
        {
            _finishGate.Release();
        }
    }

    private async Task<Measurements?> PriorValuesAsync(WorkoutDraft draft, OptionSnapshot option,
        Side side, SetKind kind, int ordinal, CancellationToken ct)
    {
        var history = await workouts.GetHistoryAsync(new(draft.OwnerId, ExerciseId: option.ExerciseId,
            OptionId: option.OptionId, To: draft.PerformedOn.AddDays(1)), ct);
        return history.Where(workout => workout.PerformedOn < draft.PerformedOn ||
                (workout.StartedAt is { } earlier && draft.StartedAt is { } start && earlier < start))
            .OrderByDescending(w => w.PerformedOn).ThenByDescending(w => w.StartedAt)
            .SelectMany(w => w.Sets)
            .FirstOrDefault(s => s.Ordinal == ordinal && Compatible(s, option, side, kind))?.Input.Values;
    }

    public static Measurements ResolvePrefill(LoadUnit unit, SetTarget? target, Measurements? prior)
    {
        static T? Prefill<T>(Target? goal, T? previous, Func<decimal, T> convert) where T : struct =>
            goal is null ? previous : goal.Exact is { } exact ? convert(exact) : null;

        return new(
            Prefill(target?.Reps, prior?.Reps, decimal.ToInt32),
            Prefill(target?.Load, prior?.Load, unit == LoadUnit.Level ? decimal.ToInt32 : Rules.Grams),
            Prefill(target?.Assistance, prior?.AssistanceGrams, Rules.Grams),
            Prefill(target?.Seconds, prior?.DurationMs, Rules.Milliseconds),
            Prefill(target?.Kilometers, prior?.DistanceMeters, Rules.Milliseconds),
            prior?.InclinePercent,
            prior?.ResistanceLevel);
    }

    private static bool Compatible(PerformedSet set, OptionSnapshot option, Side side, SetKind kind) =>
        set.Option.OptionId == option.OptionId && set.Option.ExerciseId == option.ExerciseId &&
        set.Option.Scheme == option.Scheme && set.Option.Unit == option.Unit &&
        set.Input.Side == side && set.Input.Kind == kind;

    private static WorkoutItem FindItem(WorkoutDraft draft, Guid id) =>
        draft.Items.SingleOrDefault(item => item.Id == id) ?? throw new GymException(ErrorCode.NotFound, "ExerciseNotFound");

    private static PerformedSet FindSet(WorkoutDraft draft, Guid id) =>
        draft.Sets.SingleOrDefault(set => set.Id == id) ?? throw new GymException(ErrorCode.NotFound, "SetNotFound");

    private static OpenSet RequireOpen(WorkoutDraft draft) =>
        draft.Open ?? throw new GymException(ErrorCode.Validation, "SelectSet");

    private static void CheckEquipmentGym(WorkoutDraft draft, OptionSnapshot option) =>
        Rules.Require(option.GymId is null || option.GymId == draft.GymId, ErrorCode.Validation, "ChooseLocalEquipment");

    private static void EnsureEditable(WorkoutDraft draft) =>
        Rules.Require(draft.Finish is null, ErrorCode.OperationPending, "OperationPending");

    private Task<WorkoutDraft> SaveEditAsync(WorkoutDraft before, WorkoutDraft after, CancellationToken ct)
    {
        EnsureEditable(before);
        return SaveAsync(before, after, ct);
    }

    private async Task<WorkoutDraft> SaveAsync(WorkoutDraft before, WorkoutDraft after, CancellationToken ct)
    {
        var next = after with { Revision = before.Revision + 1 };
        await store.SaveAsync(next, before.Revision, ct);
        return next;
    }
}
