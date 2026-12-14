using MyGym.Core;

namespace MyGym.Application;

public sealed record ProgressPoint(DateOnly Date, Guid WorkoutId, decimal? MaxKg, decimal? VolumeKg,
    int? MaxLevel, int WorkSets, int Warmups, int Reps, long DurationMs, long DistanceMeters, decimal? EstimatedKg);
public sealed record VisitBucket(DateOnly Start, DateOnly End, int Entries, int Days);

public static class Metrics
{
    public static decimal? ExternalVolume(PerformedSet set)
    {
        if (set.Input.Kind == SetKind.Warmup || set.Option.Scheme != MeasurementScheme.ExternalLoad ||
            set.Option.Unit != LoadUnit.Kg)
            return null;

        return Parts(set).Sum(part => part.Load.GetValueOrDefault() / 1000m *
            part.Reps.GetValueOrDefault() * (set.Input.Side == Side.SharedDumbbells ? 2 : 1));
    }

    public static decimal? Epley(PerformedSet set)
    {
        if (set.Input.Kind == SetKind.Warmup || set.Option.Scheme != MeasurementScheme.ExternalLoad ||
            set.Option.Unit != LoadUnit.Kg)
            return null;
        return Parts(set).Select(part => part is { Load: int grams, Reps: >= 1 and <= 10 }
            ? (decimal?)(grams / 1000m * (part.Reps == 1 ? 1 : 1 + 0.0333m * part.Reps.Value))
            : null).Max();
    }

    public static (decimal? Speed, decimal? MinutesPerKm) Pace(Measurements value) =>
        value is { DurationMs: > 0 and long duration, DistanceMeters: > 0 and long meters }
            ? (3600m * meters / duration, duration / (60m * meters))
            : (null, null);

    public static ProgressPoint[] Series(IEnumerable<Workout> workouts, Guid optionId, Side side)
    {
        return workouts.OrderBy(workout => workout.PerformedOn).Select(workout =>
        {
            var sets = workout.Sets.Where(set => set.Option.OptionId == optionId && set.Input.Side == side).ToArray();
            var work = sets.Where(set => set.Input.Kind != SetKind.Warmup).ToArray();
            var kg = work.Where(set => set.Option.Unit == LoadUnit.Kg &&
                set.Option.Scheme == MeasurementScheme.ExternalLoad).SelectMany(Parts).Select(part => part.Load / 1000m);
            var levels = work.Where(set => set.Option.Unit == LoadUnit.Level)
                .SelectMany(Parts).Select(part => part.Load);
            var volume = work.Select(ExternalVolume).OfType<decimal>().ToArray();
            var parts = work.SelectMany(Parts).ToArray();
            return new ProgressPoint(workout.PerformedOn, workout.Id, kg.Max(),
                volume.Length == 0 ? null : volume.Sum(), levels.Max(), work.Length, sets.Length - work.Length,
                parts.Sum(part => part.Reps ?? 0), parts.Sum(part => part.DurationMs ?? 0),
                parts.Sum(part => part.DistanceMeters ?? 0), work.Select(Epley).Max());
        }).Where(point => point.WorkSets > 0 || point.Warmups > 0).ToArray();
    }

    internal static IEnumerable<Measurements> Parts(PerformedSet set) =>
        new[] { set.Input.Values }.Concat(set.Input.DropParts ?? []);

    public static (int Entries, int Days, double? AverageMinutes, int Unknown) VisitStats(IEnumerable<Visit> visits)
    {
        var entries = visits.ToArray();
        var known = entries.Where(visit => visit.ExitedAt.HasValue)
            .Select(visit => (visit.ExitedAt!.Value - visit.EnteredAt).TotalMinutes).ToArray();
        return (entries.Length, entries.Select(visit => Rules.LocalDate(visit.EnteredAt, visit.TimeZoneId)).Distinct().Count(),
            known.Length == 0 ? null : known.Average(), entries.Count(v => v.ClosedAt.HasValue && !v.ExitedAt.HasValue));
    }

    public static VisitBucket[] VisitBuckets(IEnumerable<Visit> visits, DateOnly today, string timeZoneId, bool monthly)
    {
        var daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
        var firstDay = monthly ? new DateOnly(today.Year, today.Month, 1) : today.AddDays(-daysSinceMonday);
        var days = monthly ? DateTime.DaysInMonth(today.Year, today.Month) : 7;
        var entriesPerDay = new int[days];
        foreach (var visit in visits)
        {
            var day = Rules.LocalDate(visit.EnteredAt, timeZoneId);
            if (day >= firstDay && day <= today)
                entriesPerDay[day.DayNumber - firstDay.DayNumber]++;
        }

        var bucketSize = monthly ? 7 : 1;
        return entriesPerDay.Chunk(bucketSize).Select((counts, index) =>
        {
            var start = firstDay.AddDays(index * bucketSize);
            return new VisitBucket(start, start.AddDays(counts.Length - 1), counts.Sum(), counts.Count(count => count > 0));
        }).ToArray();
    }
}
