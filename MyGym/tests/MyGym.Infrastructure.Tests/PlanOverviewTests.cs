using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Infrastructure.Tests;

public sealed class PlanOverviewTests
{
    [Fact]
    public async Task Rotation_uses_performed_day_and_survives_plan_rename()
    {
        await using var fixture = new DemoFixture();
        await fixture.Login();
        var gym = await fixture.GetGym(DemoSeed.Century);
        var today = Rules.LocalDate(fixture.Clock.GetUtcNow(), gym.TimeZoneId);
        var plans = await fixture.Service.GetPlansAsync(DemoSeed.Member);
        var full = plans.Own.Single(plan => plan.Document.Name == "Celé telo");
        var upper = plans.Own.Single(plan => plan.Document.Name == "Vrch tela");
        var legs = plans.Own.Single(plan => plan.Document.Name == "Nohy");
        await Finish(full, today.AddDays(-6));
        await Finish(upper, today.AddDays(-3));
        await Finish(legs, today.AddYears(-1));
        var renamed = await fixture.Service.SavePlanAsync(new(full.Id, full.Version, full.OwnerId,
            full.Document with { Name = "Tréning A" }));
        Assert.NotEqual(full.VersionId, renamed.VersionId);

        var overview = await fixture.Service.GetPlanOverviewAsync(DemoSeed.Member, gym.Id);
        Assert.Equal(full.Id, overview.RecommendedOwnPlanId);
        Assert.Contains(new PlanLastWorkout(full.Id, today.AddDays(-6)), overview.LastWorkouts);
        Assert.Contains(new PlanLastWorkout(legs.Id, today.AddYears(-1)), overview.LastWorkouts);

        await Finish(renamed, today);
        Assert.Equal(upper.Id, (await fixture.Service.GetPlanOverviewAsync(DemoSeed.Member, gym.Id)).RecommendedOwnPlanId);
        fixture.Clock.Advance(TimeSpan.FromDays(50));
        Assert.Equal(plans.Own.Min(plan => plan.Id),
            (await fixture.Service.GetPlanOverviewAsync(DemoSeed.Member, gym.Id)).RecommendedOwnPlanId);

        async Task Finish(Plan plan, DateOnly day)
        {
            var workout = await fixture.Runtime.StartAsync(DemoSeed.Member, gym, plan.Document.Name,
                plan, plan.Document.Days[0].Id, day);
            var item = workout.Items[0];
            workout = await fixture.Runtime.OpenSetAsync(workout, item.Id);
            workout = await fixture.Runtime.ConfirmAsync(workout,
                new SetInput(new Measurements(Reps: 8, Load: 20_000), SetKind.Work, item.Option.DefaultSide), 0);
            await fixture.Runtime.FinishAsync(workout);
        }
    }

    [Fact]
    public async Task Long_lived_coaching_assignment_has_priority_until_relationship_ends()
    {
        await using var fixture = new DemoFixture();
        await fixture.Login("lucia");
        fixture.Clock.Advance(TimeSpan.FromDays(75));
        var overview = await fixture.Service.GetPlanOverviewAsync(DemoSeed.Client, DemoSeed.Century);
        Assert.True(overview.HasActiveAssignments);
        Assert.Equal(Assert.Single(overview.Plans.Assigned).Id, overview.RecommendedAssignmentId);

        var link = Assert.Single(await fixture.Service.GetCoachingAsync());
        await fixture.Service.EndAssignmentAsync(link.Id);
        overview = await fixture.Service.GetPlanOverviewAsync(DemoSeed.Client, DemoSeed.Century);
        Assert.False(overview.HasActiveAssignments);
        Assert.Null(overview.RecommendedAssignmentId);
    }

    [Fact]
    public async Task Saving_the_same_plan_operation_twice_creates_one_plan()
    {
        await using var fixture = new DemoFixture();
        await fixture.Login();
        var baseline = await fixture.Service.GetPlansAsync(DemoSeed.Member);
        var edit = new PlanEdit(null, 0, DemoSeed.Member, baseline.Own[0].Document with { Name = "Nový plán" });
        var operation = Guid.NewGuid();
        var first = await fixture.Service.SavePlanAsync(edit, operation, default);
        fixture.Clock.Advance(TimeSpan.FromMinutes(1));
        var replay = await fixture.Service.SavePlanAsync(edit, operation, default);
        Assert.Equal(first.Id, replay.Id);
        Assert.Equal(baseline.Own.Length + 1, (await fixture.Service.GetPlansAsync(DemoSeed.Member)).Own.Length);
        var overview = await fixture.Service.GetPlanOverviewAsync(DemoSeed.Member, DemoSeed.Century);
        Assert.Equal(first.Id, overview.RecommendedOwnPlanId);
        await Assert.ThrowsAsync<GymException>(() => fixture.Service.SavePlanAsync(
            edit with { Document = edit.Document with { Name = "Iný plán" } }, operation, default));
    }
}
