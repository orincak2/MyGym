using MyGym.Application;
using MyGym.Core;

namespace MyGym.Application.Tests;

public sealed class ProfileCalculatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly Guid Bench = Guid.NewGuid(), Legs = Guid.NewGuid();
    private static readonly Dictionary<Guid, Exercise> Catalog = new()
    {
        [Bench] = new(Bench, "0025", "Bench", "", "", [], "Hrudník", "", "", MeasurementScheme.ExternalLoad, Side.Both, true, null),
        [Legs] = new(Legs, "0739", "Leg press", "", "", [], "Nohy", "", "", MeasurementScheme.ExternalLoad, Side.Both, true, null)
    };
    private static PerformedSet Set(Guid id, int kg = 50, SetKind kind = SetKind.Work) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Legs, new(id, id, "", "", LoadUnit.Kg, MeasurementScheme.ExternalLoad, Side.Both),
            1, new(new(10, kg * 1000), kind, Side.Both));
    private static Workout Log(int ago, params PerformedSet[] sets) =>
        new(Guid.NewGuid(), Guid.Empty, Guid.Empty, Guid.NewGuid(), "", "UTC", "", Today.AddDays(-ago),
            null, null, null, [], sets, null, 1);
    private static ProfileProgress Read(params Workout[] workouts) => ProfileCalculator.Calculate(workouts, Catalog, Today);
    private static Trophy Goal(ProfileProgress data, string id) => data.Trophies.Single(t => t.Id == id);

    [Fact]
    public void Empty_history_has_fifty_unique_goals_and_no_false_red_flags()
    {
        var p = Read(Log(0, Set(Bench, 120, SetKind.Warmup)), Log(-1, Set(Bench, 100)));
        Assert.Equal(50, p.Trophies.Select(t => t.Id).Distinct().Count());
        Assert.Single(p.Trophies, t => t.Grade == TrophyGrade.Platinum && t.Target == 49);
        Assert.All(p.Trophies, t => Assert.Null(t.EarnedOn));
        Assert.All(p.Muscles, m => Assert.Equal(TrainingFrequency.NoHistory, m.Frequency));
    }

    [Fact]
    public void Calendar_month_cutoff_and_distinct_rolling_weeks_ignore_warmups_and_original_exercise()
    {
        var cutoff = Today.DayNumber - Today.AddMonths(-3).DayNumber;
        var p = Read(Log(cutoff, Set(Legs)), Log(0, Set(Bench), Set(Bench), Set(Legs, 20, SetKind.Warmup)),
            Log(7, Set(Bench)), Log(27, Set(Bench)), Log(28, Set(Bench)));
        var chest = p.Muscles.Single(m => m.Group == "Hrudník");
        Assert.Equal((4, 5, 3, TrainingFrequency.Regular), (chest.Exercises, chest.Sets, chest.ActiveWeeks, chest.Frequency));
        Assert.Equal(TrainingFrequency.Inactive, p.Muscles.Single(m => m.Group == "Nohy").Frequency);
        Assert.Equal(TrainingFrequency.Occasional, Read(Log(cutoff - 1, Set(Legs))).Muscles.Single(m => m.Group == "Nohy").Frequency);
    }

    [Fact]
    public void Records_use_confirmed_kilograms_and_distinct_exercises_in_a_single_session()
    {
        var first = Log(30, Enumerable.Range(0, 15).Select(_ => Set(Bench, 100)).ToArray());
        var p = Read(Log(0, Set(Bench, 120)), first);
        foreach (var id in new[] { "bench100", "tons10", "sets15" }) Assert.Equal(first.Id, Goal(p, id).WorkoutId);
        Assert.Equal(1, Goal(p, "ex20").Value);
        Assert.Null(Goal(p, "ex20").EarnedOn);
        var alternate = Set(Bench, 110);
        var levels = Read(Log(0, alternate with { Option = alternate.Option with { Unit = LoadUnit.Level } }));
        Assert.Null(Goal(levels, "bench100").EarnedOn);
        Assert.Equal(0, Goal(levels, "ton").Value);
        Assert.Null(Goal(Read(Log(0, Set(Legs, 200))), "bench100").EarnedOn);
    }

    [Fact]
    public void Skipped_leg_exercise_marks_only_legs_orange_for_four_weeks()
    {
        var skipped = new WorkoutItem(Guid.NewGuid(), Legs, Set(Legs).Option, [], [], null, true);
        var history = new[] { Log(1, Set(Legs), Set(Bench)), Log(8, Set(Legs), Set(Bench)), Log(15, Set(Legs), Set(Bench)) };
        var p = Read([.. history, Log(27, Set(Bench)) with { Items = [skipped] }]);
        Assert.Equal(TrainingFrequency.Occasional, p.Muscles.Single(m => m.Group == "Nohy").Frequency);
        Assert.Equal(TrainingFrequency.Regular, p.Muscles.Single(m => m.Group == "Hrudník").Frequency);
        p = Read([.. history, Log(28, Set(Bench)) with { Items = [skipped] }]);
        Assert.Equal(TrainingFrequency.Regular, p.Muscles.Single(m => m.Group == "Nohy").Frequency);
    }

    [Fact]
    public void Platinum_is_attainable_only_after_the_final_goal()
    {
        var catalog = new Dictionary<Guid, Exercise>(Catalog);
        var sets = new List<PerformedSet> { Set(Bench, 100), Set(Legs, 100) };
        foreach (var (group, id) in new[] { ("Nohy","0043"), ("Nohy","0032"), ("Ramená","0091"),
            ("Chrbát","0652"), ("Ruky","0313"), ("Brucho","0002") })
        {
            var key = Guid.NewGuid();
            catalog[key] = Catalog[Bench] with { Id = key, SourceId = id, Muscle = group };
            var set = Set(key, 100);
            if (id == "0652") set = set with { Option = set.Option with { Scheme = MeasurementScheme.Bodyweight },
                Input = set.Input with { Values = new(10) } };
            sets.Add(set);
        }
        sets.AddRange(Enumerable.Range(0, 45).Select(_ => Set(Guid.NewGuid())));
        var run = Set(Guid.NewGuid());
        sets.Add(run with { Option = run.Option with { Scheme = MeasurementScheme.Cardio },
            Input = run.Input with { Values = new(DurationMs: 3600000, DistanceMeters: 5000) } });
        var logs = Enumerable.Range(0, 250).Select(i => Log(i * 2, sets.ToArray()) with { SourceVersionId = Guid.NewGuid() }).ToArray();
        var before = ProfileCalculator.Calculate(logs.Skip(1), catalog, Today);
        Assert.Equal(48, Goal(before, "platinum").Value);
        Assert.Null(Goal(before, "platinum").EarnedOn);
        var result = ProfileCalculator.Calculate(logs, catalog, Today);
        Assert.All(result.Trophies, t => Assert.NotNull(t.EarnedOn));
        Assert.Equal(logs[0].Id, Goal(result, "platinum").WorkoutId);
    }

    [Fact]
    public void Streak_is_best_completed_run_and_does_not_expire()
    {
        var p = Read(Enumerable.Range(0, 52).Select(n => Log(100 + n * 7, Set(Bench))).ToArray());
        Assert.NotNull(Goal(p, "year").EarnedOn);
        Assert.Null(Goal(p, "platinum").EarnedOn);
        Assert.Equal(p.Trophies.Count(t => t.EarnedOn.HasValue), Goal(p, "platinum").Value);
        Assert.All(p.Muscles, m => Assert.Equal(TrainingFrequency.Inactive, m.Frequency));
    }
}
