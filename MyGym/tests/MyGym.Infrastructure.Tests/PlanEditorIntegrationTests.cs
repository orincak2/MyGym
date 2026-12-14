using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Infrastructure.Tests;

public sealed class PlanEditorIntegrationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Starting_with_a_replacement_uses_its_own_sets_and_keeps_the_original_plan(bool prescribed)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = new DemoFixture();
        await f.Login();
        var gym = await f.GetGym(DemoSeed.Century);
        var plan = (await f.Service.GetPlansAsync(DemoSeed.Member, ct)).Own.Single(p => p.Document.Name == "Celé telo");
        var day = plan.Document.Days[0];
        var first = day.Items[0];
        var squat = Assert.Single(first.Alternatives);
        if (prescribed)
        {
            squat = squat with { Targets = [new(SetKind.Top, Side.Both, new(5, 6), new(35, 40))] };
            day = day with { Items = [first with { Alternatives = [squat] }, .. day.Items.Skip(1)] };
            plan = plan with { Document = plan.Document with { Days = [day] } };
        }
        var choices = new Dictionary<Guid, Guid> { [first.Id] = squat.Option.OptionId };
        var draft = await f.Runtime.StartAsync(DemoSeed.Member, gym, plan.Document.Name, plan, day.Id,
            selectedAlternatives: choices, ct: ct);
        Assert.Equal(squat.Option, draft.Items[0].Option);
        Assert.Equal(squat.Targets, draft.Items[0].Targets);
        Assert.Equal(first.Option.ExerciseId, draft.Items[0].OriginalExerciseId);
        Assert.Equal(day.Items[1].Option, draft.Items[1].Option);
        Assert.Equal(first.Option, day.Items[0].Option);
        Assert.Equal(plan.VersionId, draft.SourceVersionId);

        var resumed = await f.Runtime.StartAsync(DemoSeed.Member, gym, plan.Document.Name, plan, day.Id, ct: ct);
        Assert.Equal(draft.Id, resumed.Id);
        Assert.Equal(squat.Option, resumed.Items[0].Option);
        var restored = await f.Runtime.ChangeOptionAsync(resumed, first.Id, first.Option, ct);
        Assert.Equal(first.WorkoutTargets(), restored.Items[0].Targets);
    }

    [Fact]
    public async Task Unknown_plan_alternative_is_rejected_before_a_workout_is_saved()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = new DemoFixture();
        await f.Login();
        var gym = await f.GetGym(DemoSeed.Century);
        var plan = (await f.Service.GetPlansAsync(DemoSeed.Member, ct)).Own.Single(p => p.Document.Name == "Celé telo");
        var day = plan.Document.Days[0];
        var choices = new Dictionary<Guid, Guid> { [day.Items[0].Id] = Guid.NewGuid() };
        var error = await Assert.ThrowsAsync<GymException>(() => f.Runtime.StartAsync(DemoSeed.Member, gym,
            plan.Document.Name, plan, day.Id, selectedAlternatives: choices, ct: ct));
        Assert.Equal(ErrorCode.Validation, error.Code);
        Assert.Null(await f.Runtime.ResumeAsync(DemoSeed.Member, ct));
    }

    [Theory]
    [InlineData(false, 40)]
    [InlineData(true, 75)]
    public async Task Transition_follows_the_exercise_and_the_final_set_stops_the_timer(bool reverse, int pause)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = new DemoFixture();
        await f.Login();
        var gym = await f.GetGym(DemoSeed.Century);
        var option = await f.Option();
        PlanItem Exercise(int seconds) => new(Guid.NewGuid(), option,
            [new(SetKind.Work, Side.Both, RestSeconds: seconds)], [], null);
        var first = Exercise(40);
        var second = Exercise(75);
        var day = new PlanDay(Guid.NewGuid(), "A", reverse ? [second, first] : [first, second]);
        var plan = await f.Service.SavePlanAsync(new(null, 0, DemoSeed.Member, new("Poradie", [day])), ct);
        var draft = await f.Runtime.StartAsync(DemoSeed.Member, gym, "Poradie", plan, day.Id, ct: ct);
        foreach (var item in day.Items)
        {
            draft = await f.Runtime.OpenSetAsync(draft, item.Id, ct);
            draft = await f.Runtime.ConfirmAsync(draft, new(new(Reps: 8, Load: 30000), SetKind.Work, Side.Both), 90, ct);
            Assert.Equal(item == day.Items[0] ? pause * 1000L : 0L, draft.RestDurationMs);
        }
        Assert.Null(draft.RestUntil);
    }

    [Fact]
    public async Task Reopened_plan_applies_per_set_weights_and_rests_in_the_workout()
    {
        await using var fixture = new DemoFixture();
        await fixture.Login();
        var gym = await fixture.GetGym(DemoSeed.Century);
        var ct = TestContext.Current.CancellationToken;
        var source = (await fixture.Service.GetPlansAsync(DemoSeed.Member, ct)).Own
            .Single(p => p.Document.Name == "Celé telo").Document.Days[0].Items[0];
        var side = source.Option.DefaultSide;
        var item = source with
        {
            DefaultRestSeconds = 150,
            Note = "Nastavenie stroja",
            Targets =
            [
                new(SetKind.Warmup, side, new(12, 12), new(30, 30), RestSeconds: 40),
                new(SetKind.Top, side, new(6, 6), new(80, 80), Note: "Pokyn k sérii", RpeHalfPoints: 16),
                new(SetKind.BackOff, side, new(8, 8), new(65, 65), RestSeconds: 0)
            ]
        };
        var day = new PlanDay(Guid.NewGuid(), "Deň A", [item]);
        var saved = await fixture.Service.SavePlanAsync(new(null, 0, DemoSeed.Member, new("Rozpis", [day])), ct);
        var plan = (await fixture.Service.GetPlansAsync(DemoSeed.Member, ct)).Own.Single(p => p.Id == saved.Id);
        var read = Assert.Single(Assert.Single(plan.Document.Days).Items);
        Assert.Equal("Nastavenie stroja", read.Note);
        Assert.Equal(150, read.DefaultRestSeconds);
        Assert.Null(read.Targets[1].RestSeconds);
        var draft = await fixture.Runtime.StartAsync(DemoSeed.Member, gym, plan.Document.Name, plan, day.Id, ct: ct);
        var targets = Assert.Single(draft.Items).Targets;
        Assert.Equal("Pokyn k sérii", targets[1].Note);
        Assert.Equal(16, targets[1].RpeHalfPoints);
        foreach (var (kind, grams, reps, seconds) in new[]
        {
            (SetKind.Warmup, 30000, 12, 40), (SetKind.Top, 80000, 6, 150), (SetKind.BackOff, 65000, 8, 0)
        })
        {
            draft = await fixture.Runtime.OpenSetAsync(draft, item.Id, ct);
            var input = draft.Open!.Input;
            Assert.Equal(kind, input.Kind);
            Assert.Equal(grams, input.Values.Load);
            Assert.Equal(reps, input.Values.Reps);
            draft = await fixture.Runtime.ConfirmAsync(draft, input, 90, ct);
            Assert.Equal(seconds * 1000L, draft.RestDurationMs);
            Assert.Equal(seconds > 0, draft.RestUntil.HasValue);
        }
    }
}
