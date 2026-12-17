using MyGym.Application;
using MyGym.Core;

namespace MyGym.Application.Tests;

public sealed class ExerciseDetailTests
{
    [Fact]
    public void Equipment_preference_respects_disconnect_and_plan_context()
    {
        var gym = Guid.NewGuid();
        var legPress = Guid.NewGuid();
        var first = new ExecutionOption(Guid.NewGuid(), gym, legPress, "Leg press", [], true,
            MeasurementScheme.ExternalLoad, Side.Both);
        var second = first with { Id = Guid.NewGuid() };
        Assert.Null(ExerciseGuide.Select([], null, null));
        Assert.Null(ExerciseGuide.Select([first], null, Guid.Empty));
        Assert.Same(first, ExerciseGuide.Select([first], null, Guid.NewGuid()));
        Assert.Same(second, ExerciseGuide.Select([first, second], null, second.Id));
        Assert.Same(first, ExerciseGuide.Select([first, second], first.Id, second.Id));
    }

    [Fact]
    public void Changing_one_position_keeps_other_settings_and_the_private_note()
    {
        var draft = new ExerciseNoteDraft("Sedadlo 4, opierka 2.\nChodidlá vyššie.", MeasurementScheme.ExternalLoad);
        Assert.True(draft.TryStep("Doraz", 1));
        Assert.True(draft.TryStep("Opierka", 1));
        Assert.Equal("Sedadlo 4.", draft.OtherSettings(["Opierka", "Doraz"]));
        Assert.Equal("Chodidlá vyššie.", draft.FreeText);
        draft.FreeText = "Užší postoj.";
        var reopened = new ExerciseNoteDraft(draft.Text, MeasurementScheme.ExternalLoad);
        Assert.Equal("Užší postoj.", reopened.FreeText);
        Assert.Equal("3", reopened.Value("Opierka"));
        Assert.Equal("1", reopened.Value("Doraz"));
        Assert.Equal("4", reopened.Value("Sedadlo"));
        Assert.True(reopened.TryStep("Doraz", -1));
        Assert.Equal("Sedadlo 4, opierka 3.\nUžší postoj.", reopened.Text);
    }

    [Fact]
    public void History_tracks_actual_substitutions_by_machine_and_progress_skips_warmups()
    {
        var original = Guid.NewGuid();
        var exercise = Guid.NewGuid();
        var a = new OptionSnapshot(exercise, Guid.NewGuid(), "Tlak", "Stroj A", LoadUnit.Kg,
            MeasurementScheme.ExternalLoad, Side.Both);
        var b = a with { OptionId = Guid.NewGuid(), Equipment = "Stroj B" };
        PerformedSet Set(OptionSnapshot machine, int kg, int reps, Side side = Side.Both, SetKind kind = SetKind.Work) =>
            new(Guid.NewGuid(), Guid.NewGuid(), original, machine, 1, new(new(Reps: reps, Load: kg * 1000), kind, side));
        var training = new Workout(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Fitko",
            "Europe/Bratislava", "Nohy", new DateOnly(2026, 12, 14), null, null, null, [],
            [Set(a, 20, 15, kind: SetKind.Warmup), Set(a, 55, 12), Set(a, 60, 10), Set(a, 65, 10),
             Set(a, 25, 4, Side.Left), Set(b, 80, 8)], null, 1);
        Assert.Empty(ExerciseResult.History([training], original));
        var all = ExerciseResult.History([training], exercise);
        Assert.Equal(2, all.Length);
        Assert.Equal(80000, Assert.Single(ExerciseResult.History([training], exercise, b.OptionId)).BestSet.Input.Values.Load);
        var result = Assert.Single(ExerciseResult.Progress(all, a.OptionId, Side.Both));
        Assert.Equal(1910m, result.VolumeKg);
        Assert.Equal(65m, result.MaxKg);
        Assert.Equal(100m, Assert.Single(ExerciseResult.Progress(all, a.OptionId, Side.Left)).VolumeKg);
        Assert.Empty(ExerciseResult.Progress(all, a.OptionId, Side.Right));
    }
}
