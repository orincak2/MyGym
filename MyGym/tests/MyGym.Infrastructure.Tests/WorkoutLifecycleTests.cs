using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Infrastructure.Tests;

public sealed class WorkoutLifecycleTests
{
    [Fact]
    public async Task Summary_note_preserves_end_and_operation_and_cannot_change_after_submit()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft();
        draft = await f.Runtime.ConfirmAsync(draft, Work(), 0);
        draft = await f.Runtime.FreezeAsync(draft, null);
        var frozen = draft.Finish!;
        f.Clock.Advance(TimeSpan.FromMinutes(3));
        draft = await f.Runtime.SetSummaryNoteAsync(draft, "  Dobrý tréning  ");
        Assert.Equal(frozen.FrozenEnd, draft.Finish!.FrozenEnd);
        Assert.Equal(frozen.OperationId, draft.Finish.OperationId);
        Assert.Equal("Dobrý tréning", draft.Finish.Workout!.Note);
        f.Faults.Set(DemoFault.TimeoutAfterCommit);
        await Assert.ThrowsAsync<GymException>(() => f.Runtime.FinishAsync(draft));
        var pending = draft with { Finish = draft.Finish with { Submitted = true } };
        await Assert.ThrowsAsync<GymException>(() => f.Runtime.SetSummaryNoteAsync(pending, "Nesmie sa zmeniť"));
        var receipt = await f.Runtime.FinishAsync(pending);
        var saved = (await f.Service.GetWorkoutAsync(receipt.WorkoutId!.Value)).Workout;
        Assert.Equal("Dobrý tréning", saved.Note);
        Assert.Equal(frozen.FrozenEnd, saved.EndedAt);
    }

    [Fact]
    public async Task T06_T07_Gym_switch_is_atomic_and_retries_frozen_ended_at_once()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft();
        draft = await f.Runtime.ConfirmAsync(draft, Work(), 0);
        draft = await f.Runtime.OpenSetAsync(draft, draft.Items[0].Id);
        draft = await f.Runtime.ConfirmAsync(draft, Work(), 90);
        draft = await f.Runtime.OpenSetAsync(draft, draft.Items[0].Id);
        draft = await f.Runtime.UpdateOpenSetAsync(draft, Work());
        draft = await f.Runtime.FreezeAsync(draft, DemoSeed.North);
        var frozen = draft.Finish!;
        var baseline = (await f.Service.GetHistoryAsync(new(DemoSeed.Member))).Length;
        f.Faults.Set(DemoFault.StorageFailure);
        var failure = await Assert.ThrowsAsync<GymException>(() => f.Runtime.FinishAsync(draft, DemoSeed.North));
        Assert.Equal(ErrorCode.StorageFailure, failure.Code);
        Assert.Equal(DemoSeed.Century, (await f.Service.GetSessionAsync())!.GymId);
        var recovered = (await f.Drafts.GetAsync(DemoSeed.Member))!;
        Assert.NotNull(recovered.Open);
        Assert.Equal(frozen.FrozenEnd, recovered.Finish!.FrozenEnd);
        Assert.Equal(baseline, (await f.Service.GetHistoryAsync(new(DemoSeed.Member))).Length);

        f.Clock.Advance(TimeSpan.FromMinutes(15));
        f.Faults.Set(DemoFault.TimeoutAfterCommit);
        var unknown = await Assert.ThrowsAsync<GymException>(() => f.Runtime.FinishAsync(recovered, DemoSeed.North));
        Assert.Equal(ErrorCode.OperationPending, unknown.Code);
        f.Reopen();
        var retry = await f.Runtime.FinishAsync(recovered, DemoSeed.North);
        Assert.Equal(frozen.OperationId, retry.OperationId);
        Assert.Equal(DemoSeed.North, (await f.Service.GetSessionAsync())!.GymId);
        Assert.Null(await f.Drafts.GetAsync(DemoSeed.Member));
        var completed = (await f.Service.GetWorkoutAsync(retry.WorkoutId!.Value)).Workout;
        Assert.Equal(2, completed.Sets.Length);
        Assert.Equal(frozen.FrozenEnd, completed.EndedAt);
        Assert.Equal(baseline + 1, (await f.Service.GetHistoryAsync(new(DemoSeed.Member))).Length);
    }

    [Fact]
    public async Task T08_Switch_discards_open_only_draft_without_completed_workout()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft();
        draft = await f.Runtime.UpdateOpenSetAsync(draft, Work());
        var baseline = (await f.Service.GetHistoryAsync(new(DemoSeed.Member))).Length;
        var outcome = await f.Runtime.FinishAsync(draft, DemoSeed.North);
        Assert.Null(outcome.WorkoutId);
        Assert.Null(await f.Drafts.GetAsync(DemoSeed.Member));
        Assert.Equal(baseline, (await f.Service.GetHistoryAsync(new(DemoSeed.Member))).Length);
    }

    [Fact]
    public async Task T20_T21_Durable_set_survives_restart_edit_and_undo_without_new_rest()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft();
        var firstOption = draft.Items[0].Option;
        draft = await f.Runtime.ConfirmAsync(draft, Work(), 60);
        var rest = draft.RestUntil;
        f.Reopen();
        draft = (await f.Drafts.GetAsync(DemoSeed.Member))!;
        var set = Assert.Single(draft.Sets);
        var alternate = await f.Option("0043");
        draft = await f.Runtime.ChangeOptionAsync(draft, draft.Items[0].Id, alternate);
        Assert.Equal(firstOption, Assert.Single(draft.Sets).Option);
        draft = await f.Runtime.EditSetAsync(draft, set.Id, Work(12));
        Assert.Equal(rest, draft.RestUntil);
        draft = await f.Runtime.RemoveSetAsync(draft, set.Id);
        Assert.Empty(draft.Sets);
        draft = await f.Runtime.UndoRemoveAsync(draft);
        Assert.Equal(set.Id, Assert.Single(draft.Sets).Id);
        Assert.Equal(12, Assert.Single(draft.Sets).Input.Values.Reps);
        Assert.Equal(rest, draft.RestUntil);
    }

    [Fact]
    public async Task T22_Treadmill_stop_is_not_a_confirmation()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft(exercise: "0684");
        draft = await f.Runtime.RunIntervalAsync(draft);
        f.Reopen();
        f.Clock.Advance(TimeSpan.FromSeconds(30));
        draft = (await f.Drafts.GetAsync(DemoSeed.Member))!;
        draft = await f.Runtime.PauseOrStopIntervalAsync(draft, false);
        var elapsed = draft.Timer.AccumulatedMs;
        f.Clock.Advance(TimeSpan.FromSeconds(90));
        draft = await f.Runtime.PauseOrStopIntervalAsync(draft, true);
        Assert.Equal(elapsed, draft.Open!.Input.Values.DurationMs);
        Assert.Empty(draft.Sets);
        draft = await f.Runtime.ConfirmAsync(draft, draft.Open.Input, 0);
        Assert.Null(Assert.Single(draft.Sets).Input.Values.DistanceMeters);
    }

    [Fact]
    public async Task T23_Rest_deadline_recovers_and_clock_change_does_not_run_it_twice()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft();
        draft = await f.Runtime.ConfirmAsync(draft, Work(), 90);
        f.Clock.Advance(TimeSpan.FromHours(-1));
        Assert.InRange(f.Runtime.RestRemainingMilliseconds(draft), 88_000L, 90_000L);
        f.Clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(100));
        f.Reopen();
        draft = (await f.Drafts.GetAsync(DemoSeed.Member))!;
        Assert.Equal(0, f.Runtime.RestRemainingMilliseconds(draft));
        draft = await f.Runtime.AdjustRestAsync(draft, 30);
        Assert.InRange(f.Runtime.RestRemainingMilliseconds(draft), 28_000L, 30_000L);
        draft = await f.Runtime.AdjustRestAsync(draft, 0);
        Assert.Equal(0, f.Runtime.RestRemainingMilliseconds(draft));
    }

    [Fact]
    public async Task T24_Superset_uses_intermediate_rest_then_main_rest()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var exercise = await f.Option();
        var items = new[]
        {
            new PlanItem(Guid.NewGuid(), exercise, [new(SetKind.Work, Side.Both, IntermediateRestSeconds: 15)], [], "A"),
            new PlanItem(Guid.NewGuid(), exercise, [new(SetKind.Work, Side.Both, RestSeconds: 60)], [], "A"),
            new PlanItem(Guid.NewGuid(), exercise, [new(SetKind.Work, Side.Both)], [], null)
        };
        var day = new PlanDay(Guid.NewGuid(), "A", items);
        var plan = new Plan(Guid.NewGuid(), Guid.NewGuid(), DemoSeed.Member, DemoSeed.Member, 1, new("Test", [day]), false, null);
        var draft = await f.Runtime.StartAsync(DemoSeed.Member, await f.GetGym(DemoSeed.Century), "Test", plan, day.Id);
        draft = await f.Runtime.OpenSetAsync(draft, items[0].Id);
        draft = await f.Runtime.ConfirmAsync(draft, Work(), 30);
        Assert.Equal(15_000, draft.RestDurationMs);
        draft = await f.Runtime.OpenSetAsync(draft, items[1].Id);
        draft = await f.Runtime.ConfirmAsync(draft, Work(), 30);
        Assert.Equal(60_000, draft.RestDurationMs);
        Assert.Equal(2, draft.Sets.Length);
    }

    [Fact]
    public async Task T26_Backdated_workout_does_not_invent_times()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var date = new DateOnly(2025, 3, 28);
        var draft = await f.Draft(day: date);
        Assert.Null(draft.Open!.Input.Values.Load);
        draft = await f.Runtime.ConfirmAsync(draft, Work(), 0);
        var result = await f.Runtime.FinishAsync(draft);
        var workout = (await f.Service.GetWorkoutAsync(result.WorkoutId!.Value)).Workout;
        Assert.Equal(date, workout.PerformedOn);
        Assert.Null(workout.StartedAt);
        Assert.Null(workout.EndedAt);
    }

    [Fact]
    public async Task T27_T28_T29_Assignment_is_global_cross_gym_audited_and_rechecked_on_write()
    {
        await using var f = new DemoFixture();
        await f.Login("peter");
        var target = await f.Service.FindClientAsync(DemoSeed.Century, "ALEX@example.test");
        var link = await f.Service.AssignClientAsync(DemoSeed.Century, target!.Id);
        await f.Login("marek");
        Assert.Null(await f.Service.FindClientAsync(DemoSeed.Century, target.Email));
        await Assert.ThrowsAsync<GymException>(() => f.Service.AssignClientAsync(DemoSeed.Century, target.Id));

        await f.Login("peter");
        var existing = Assert.Single(await f.Service.GetHistoryAsync(new(DemoSeed.Client, GymId: DemoSeed.North)));
        var set = existing.Sets[1];
        var edited = await f.Service.ReviseAsync(new(existing.Id, set.Id, Work(13), "Oprava zápisu", existing.Version));
        Assert.Equal(DemoSeed.Client, edited.Workout.OwnerId);
        Assert.Equal(DemoSeed.Trainer, edited.Workout.ActorId);
        Assert.Equal(DemoSeed.Trainer, Assert.Single(edited.Revisions).ActorId);
        await Assert.ThrowsAsync<GymException>(() => f.Service.ReviseAsync(new(existing.Id, set.Id, Work(), "Kolízia", existing.Version)));

        await f.Login("alex");
        Assert.Contains(await f.Service.GetInboxAsync(), message => message.TargetId == link.Id);
        await f.Login("peter");
        var draft = await f.Draft(target.Id);
        await f.Login("alex");
        await f.Service.EndAssignmentAsync(link.Id);
        await f.Login("peter");
        Assert.Equal(ErrorCode.Revoked,
            (await Assert.ThrowsAsync<GymException>(() => f.Runtime.ConfirmAsync(draft, Work(), 0))).Code);
        Assert.Equal(ErrorCode.Revoked,
            (await Assert.ThrowsAsync<GymException>(() => f.Service.GetHistoryAsync(new(target.Id)))).Code);
    }

    [Fact]
    public async Task T18_Assigned_version_and_personal_copy_survive_original_edits()
    {
        await using var f = new DemoFixture();
        await f.Login("peter");
        var original = Assert.Single((await f.Service.GetPlansAsync(DemoSeed.Trainer)).Own);
        var assigned = await f.Service.AssignPlanAsync(original.Id, original.VersionId, DemoSeed.Client);
        await f.Login("lucia");
        var copy = await f.Service.CopyAssignedPlanAsync(assigned.Id);
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Equal(original.VersionId, copy.SourceVersionId);
        await f.Service.SavePlanAsync(new(copy.Id, copy.Version, DemoSeed.Client, copy.Document with { Name = "Kópia klienta" }));
        await f.Login("peter");
        await f.Service.SavePlanAsync(new(original.Id, original.Version, DemoSeed.Trainer, original.Document with { Name = "Nová verzia" }));
        await f.Login("lucia");
        var list = await f.Service.GetPlansAsync(DemoSeed.Client);
        Assert.Equal("Kópia klienta", Assert.Single(list.Own).Document.Name);
        Assert.Equal("Celé telo", Assert.Single(list.Assigned).Plan.Document.Name);
    }

    private static SetInput Work(int reps = 8) => new(new(reps, 70_000), SetKind.Work, Side.Both);
}
