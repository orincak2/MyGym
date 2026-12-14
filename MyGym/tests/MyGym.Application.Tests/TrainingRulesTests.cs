using MyGym.Application;
using MyGym.Core;

namespace MyGym.Application.Tests;

public sealed class TrainingRulesTests
{
    private static readonly Guid ExerciseId = Guid.NewGuid();
    private static readonly Guid OptionId = Guid.NewGuid();
    private static readonly OptionSnapshot Dumbbells = new(ExerciseId, OptionId, "Tlak", "Jednoručky", LoadUnit.Kg,
        MeasurementScheme.ExternalLoad, Side.SharedDumbbells);

    [Fact]
    public void T25_Bilateral_volume_and_epley_vectors_match_shared_specification()
    {
        var initial = Weight(10, 8, Side.SharedDumbbells);
        var next = Weight(12, 8, Side.SharedDumbbells);
        Assert.Equal(160m, Metrics.ExternalVolume(initial));
        Assert.Equal(192m, Metrics.ExternalVolume(next));
        Assert.Equal(352m, Metrics.ExternalVolume(initial) + Metrics.ExternalVolume(next));
        Assert.Equal(80m, Metrics.ExternalVolume(Weight(10, 8, Side.Left)));
        Assert.Equal(80m, Metrics.ExternalVolume(Weight(10, 8, Side.Right)));
        Assert.Equal(79.98m, Metrics.Epley(Weight(60, 10, Side.Both)));
        Assert.Equal(12.664m, Metrics.Epley(initial));
        Assert.Equal(60m, Metrics.Epley(Weight(60, 1, Side.Both)));
        Assert.Null(Metrics.Epley(Weight(60, 11, Side.Both)));
    }

    [Fact]
    public void T24_Warmup_and_levels_do_not_feed_kg_metrics_and_drop_parts_count_once()
    {
        var warmup = Weight(20, 10, Side.Both);
        warmup = warmup with { Input = warmup.Input with { Kind = SetKind.Warmup } };
        Assert.Null(Metrics.Epley(warmup));
        Assert.Null(Metrics.ExternalVolume(warmup));
        var level = warmup with { Option = Dumbbells with { Unit = LoadUnit.Level }, Input = warmup.Input with { Kind = SetKind.Work } };
        Assert.Null(Metrics.Epley(level));
        Assert.Null(Metrics.ExternalVolume(level));
        var drop = Weight(12, 8, Side.SharedDumbbells);
        drop = drop with { Input = drop.Input with { Kind = SetKind.Drop, DropParts = [new(8, 10_000)], RpeHalfPoints = 17 } };
        Rules.ValidateSet(Dumbbells, drop.Input);
        Assert.Equal(352m, Metrics.ExternalVolume(drop));
        Assert.Throws<GymException>(() => Rules.ValidateSet(Dumbbells, drop.Input with { RpeHalfPoints = 21 }));
    }

    [Fact]
    public void T25_Cardio_pace_requires_a_distance()
    {
        Assert.Equal((12m, 5m), Metrics.Pace(new(DurationMs: 300_000, DistanceMeters: 1000)));
        Assert.Equal((null, null), Metrics.Pace(new(DurationMs: 300_000)));
    }

    [Fact]
    public void T19_Target_range_suppresses_prefill_only_for_that_field()
    {
        var targets = new SetTarget(SetKind.Work, Side.Both, new(8, 12), new(75, 75));
        var value = WorkoutRuntime.ResolvePrefill(LoadUnit.Kg, targets, new(Reps: 10, Load: 60_000));
        Assert.Null(value.Reps);
        Assert.Equal(75_000, value.Load);
        var level = WorkoutRuntime.ResolvePrefill(LoadUnit.Level, new(SetKind.Work, Side.Both, new(4, 4), new(6, 6)), null);
        Assert.Equal(6, level.Load);
        Assert.Equal(4, level.Reps);
    }

    [Fact]
    public void T18_Assignment_requires_full_main_prescriptions_and_allows_missing_alternate_prescriptions()
    {
        var plan = new PlanDocument("Plán", [new(Guid.NewGuid(), "A",
            [new(Guid.NewGuid(), Dumbbells, [new(SetKind.Work, Side.SharedDumbbells, new(8, 10))],
                [new(Dumbbells with { OptionId = Guid.NewGuid() }, [])], null)])]);
        Rules.ValidatePlan(plan, false);
        Assert.Throws<GymException>(() => Rules.ValidatePlan(plan, true));
        var day = plan.Days[0];
        var item = day.Items[0];
        var complete = plan with { Days = [day with { Items = [item with { Targets = [item.Targets[0] with { Load = new(10, 12) }] }] }] };
        Rules.ValidatePlan(complete, true);
    }

    [Fact]
    public void T10_Visit_stats_count_days_and_exclude_unknown_durations()
    {
        var time = new DateTimeOffset(2026, 3, 29, 0, 20, 0, TimeSpan.Zero);
        var visit = new Visit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Fitko", "Europe/Bratislava",
            time, time.AddMinutes(60), time.AddMinutes(61), ExitSource.Manual, 1);
        var missing = visit with { Id = Guid.NewGuid(), ExitedAt = null, Source = ExitSource.DayBoundaryUnknownExit };
        var differentDay = visit with { Id = Guid.NewGuid(), EnteredAt = time.AddDays(1),
            ExitedAt = time.AddDays(1).AddMinutes(30), ClosedAt = time.AddDays(1).AddMinutes(30) };
        Assert.Equal((3, 2, 45d, 1), Metrics.VisitStats([visit, missing, differentDay]));
        Assert.Equal(new DateOnly(2026, 3, 29), Rules.LocalDate(time, "Europe/Bratislava"));
    }

    [Fact]
    public void T13_Cancellation_and_penalty_boundaries_include_only_the_specified_endpoints()
    {
        var now = DateTimeOffset.Parse("2026-11-15T12:00:00Z");
        Assert.True(Rules.IsPenaltyInWindow(now.AddDays(-90), now));
        Assert.False(Rules.IsPenaltyInWindow(now.AddDays(-90).AddMilliseconds(-1), now));
        Assert.False(Rules.IsPenaltyInWindow(now, now));
        Assert.False(Rules.LateCancellation(now, now, false));
        Assert.True(Rules.LateCancellation(now.AddMilliseconds(1), now, false));
        Assert.False(Rules.LateCancellation(now.AddHours(1), now, true));
    }

    [Fact]
    public void T04_Theme_rejects_inadequate_contrast_and_unknown_fonts()
    {
        var theme = ThemeRules.Default(Guid.NewGuid());
        Assert.True(ThemeRules.IsValid(theme));
        Assert.False(ThemeRules.IsValid(theme with { Light = theme.Light with { Text = theme.Light.Surface } }));
        Assert.False(ThemeRules.IsValid(theme with { FontKey = "Unbundled" }));
    }

    [Fact]
    public void Card_outline_accepts_optional_hex_colors_for_both_palettes()
    {
        var theme = ThemeRules.Default(Guid.NewGuid());
        Assert.True(ThemeRules.IsValid(theme with { CardOutline = new(true, "#135790", "#C03F2e") }));
        Assert.True(ThemeRules.IsValid(theme with { CardOutline = new(false) }));
        Assert.False(ThemeRules.IsValid(theme with { CardOutline = new(true, LightColor: "red") }));
        Assert.False(ThemeRules.IsValid(theme with { CardOutline = new(true, DarkColor: "#GGGGGG") }));
    }

    [Fact]
    public void Theme_radii_use_independent_values_and_preserve_legacy_fallbacks()
    {
        var defaults = ThemeRules.Default(Guid.NewGuid());
        Assert.Equal(18, ThemeRules.CardCornerRadius(defaults));
        Assert.Equal(14, ThemeRules.ButtonCornerRadius(defaults));
        var legacy = defaults with { Radius = 26.5 };
        Assert.Equal(26.5, ThemeRules.CardCornerRadius(legacy));
        Assert.Equal(27, ThemeRules.ButtonCornerRadius(legacy));

        var custom = legacy with { CardRadius = 0, ButtonRadius = 32 };
        Assert.True(ThemeRules.IsValid(custom));
        Assert.Equal(0, ThemeRules.CardCornerRadius(custom));
        Assert.Equal(32, ThemeRules.ButtonCornerRadius(custom));
        Assert.False(ThemeRules.IsValid(custom with { CardRadius = 33 }));
        Assert.False(ThemeRules.IsValid(custom with { ButtonRadius = -1 }));
    }

    [Fact]
    public void T09_Qr_symbol_uses_fixed_version_and_level()
    {
        var symbol = EntryQr.Encode("mygym-demo:v1:00000000000000000000000000000000:1794747600");
        Assert.Equal(33, symbol.GetLength(0));
        Assert.Equal(33, symbol.GetLength(1));
        Assert.True(symbol[3, 3]);
        Assert.False(symbol[4, 4 - 3]);
        Assert.True(symbol[8, 25]);
        Assert.Throws<ArgumentException>(() => EntryQr.Encode(new string('x', 79)));
    }

    private static PerformedSet Weight(int kg, int reps, Side side) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Dumbbells, 1, new(new(reps, kg * 1000), SetKind.Work, side));
}
