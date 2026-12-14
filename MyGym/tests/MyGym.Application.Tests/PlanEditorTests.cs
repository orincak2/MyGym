using MyGym.Application;
using MyGym.Core;

namespace MyGym.Application.Tests;

public sealed class PlanEditorTests
{
    private static readonly OptionSnapshot Option = new(Guid.NewGuid(), Guid.NewGuid(), "Leg press 45°",
        "Leg press 01", LoadUnit.Kg, MeasurementScheme.ExternalLoad, Side.Both);
    private static SetTarget Series(SetKind kind, int? seconds = null) =>
        new(kind, Side.Both, new Target(8, 10), new Target(60, 60), RestSeconds: seconds);
    private static PlanDocument Document(PlanItem item) => new("Celé telo", [new(Guid.NewGuid(), "Deň A", [item])]);

    [Fact]
    public void ExerciseDefaultOnlyFillsMissingIntervalsAndDoesNotMutateThePlan()
    {
        PlanItem item = new(Guid.NewGuid(), Option, [Series(SetKind.Warmup, 40), Series(SetKind.Top, 0),
            Series(SetKind.BackOff)], [], null, DefaultRestSeconds: 150);
        Rules.ValidatePlan(Document(item), true);
        Assert.Equal(new int?[] { 40, 0, 150 }, item.WorkoutTargets().Select(s => s.RestSeconds));
        Assert.Null(item.Targets[2].RestSeconds);
        Assert.Null((item with { DefaultRestSeconds = null }).WorkoutTargets()[2].RestSeconds);
    }

    [Fact]
    public void OldPlanVersionsKeepTheirKindsAndNewTypesRoundTrip()
    {
        Assert.Equal((0, 1, 2), ((int)SetKind.Work, (int)SetKind.Warmup, (int)SetKind.Drop));
        var sets = Enum.GetValues<SetKind>().Select(kind => Series(kind) with
        {
            Note = "Rozsah", RpeHalfPoints = 15, DropParts = kind == SetKind.Drop ? [new(10, 40000)] : null
        }).ToArray();
        var doc = Document(new(Guid.NewGuid(), Option, sets, [], null, "Pokyn k cviku", 60));
        var read = System.Text.Json.JsonSerializer.Deserialize<PlanDocument>(System.Text.Json.JsonSerializer.Serialize(doc))!;
        Rules.ValidatePlan(read, true);
        var item = read.Days[0].Items[0];
        Assert.Equal("Pokyn k cviku", item.Note);
        Assert.Equal(60, item.DefaultRestSeconds);
        Assert.Equal(Enum.GetValues<SetKind>(), item.Targets.Select(t => t.Kind));
        Assert.Equal(40000, item.Targets[2].DropParts!.Single().Load);
        Assert.All(item.Targets, s => Assert.Equal(15, s.RpeHalfPoints));
    }

    [Fact]
    public void AlternativeEditsKeepMainPrescriptionAndOriginalSnapshotIntact()
    {
        var other = Option with { OptionId = Guid.NewGuid(), ExerciseId = Guid.NewGuid(), Name = "Drep" };
        var plan = new PlanItem(Guid.NewGuid(), Option, [Series(SetKind.Work, 90)],
            [new(other, [Series(SetKind.Warmup)])], "A", "Sedadlo 4.", 75);
        var draft = new PlanPrescriptionDraft(plan);
        var replacement = draft.Rows[1];
        draft.Update(replacement with { Targets = [Series(SetKind.Top, 120), Series(SetKind.BackOff)] });
        var result = draft.Build();
        Assert.Equal(plan.Id, result.Id);
        Assert.Equal(plan.Targets, result.Targets);
        Assert.Equal(("A", "Sedadlo 4.", 75), (result.Superset, result.Note, result.DefaultRestSeconds));
        Assert.Equal(other, result.Alternatives.Single().Option);
        Assert.Equal(120, result.Alternatives[0].Targets[0].RestSeconds);
        Assert.Equal(SetKind.Warmup, plan.Alternatives[0].Targets.Single().Kind);
        draft.Remove(replacement.Id);
        Assert.Empty(draft.Build().Alternatives);
        Assert.Single(plan.Alternatives);
    }

    [Fact]
    public void AddingAnotherAlternativeKeepsTheMainExerciseAndTheFirstAlternativesSets()
    {
        var squat = Option with { OptionId = Guid.NewGuid(), ExerciseId = Guid.NewGuid(), Name = "Drep" };
        var lunge = Option with { OptionId = Guid.NewGuid(), ExerciseId = Guid.NewGuid(), Name = "Výpad" };
        var first = new PlanAlternative(squat, [Series(SetKind.Top, 120)]);
        var original = new PlanItem(Guid.NewGuid(), Option, [Series(SetKind.Work, 90)],
            [first], "A", "Sedadlo 4.", 75);

        var draft = new PlanPrescriptionDraft(original);
        Assert.True(draft.CanAdd);
        draft.Add(lunge);
        var result = draft.Build();

        Assert.Equal(original, result with { Alternatives = original.Alternatives });
        Assert.Single(original.Alternatives);
        Assert.Equal(first, result.Alternatives[0]);
        Assert.Equal(lunge, result.Alternatives[1].Option);
        Assert.Empty(result.Alternatives[1].Targets);
        Assert.False(new PlanPrescriptionDraft(result).CanAdd);
    }

    [Fact]
    public void AlternativesCanBeEmptyButMustBeUniqueAndAtMostTwo()
    {
        var draft = new PlanPrescriptionDraft(new(Guid.NewGuid(), Option, [Series(SetKind.Work)], [], null));
        var other = Option with { OptionId = Guid.NewGuid() };
        Assert.Throws<GymException>(() => draft.Add(Option));
        var id = draft.Add(other);
        Assert.Throws<GymException>(() => draft.Add(other));
        draft.Add(other with { OptionId = Guid.NewGuid() });
        Assert.False(draft.CanAdd);
        Assert.Throws<GymException>(() => draft.Add(other with { OptionId = Guid.NewGuid() }));
        Assert.Throws<GymException>(() => draft.Remove(draft.Main.Id));
        Assert.All(draft.Build().Alternatives, alternative => Assert.Empty(alternative.Targets));
        draft.Remove(id);
        Assert.True(draft.Accepts(other.OptionId));
        Assert.Single(draft.Build().Alternatives);
    }

    [Fact]
    public void InvalidPlanDataIsRejectedBeforeSave()
    {
        var set = Series(SetKind.Failure);
        PlanItem item = new(Guid.NewGuid(), Option, [set], [], null);
        foreach (var invalid in new[] { set with { RestSeconds = -1 }, set with { Kind = (SetKind)99 },
                     set with { RpeHalfPoints = 21 }, set with { DropParts = [new(8, 30000)] } })
            Assert.Throws<GymException>(() => Rules.ValidatePlan(Document(item with { Targets = [invalid] }), false));
        Assert.Throws<GymException>(() => Rules.ValidatePlan(Document(item with { DefaultRestSeconds = 7201 }), false));
    }
}
