using MyGym.Core;

namespace MyGym.Application;

public sealed record ExerciseResult(Workout Workout, OptionSnapshot Option, PerformedSet[] Sets)
{
    public PerformedSet BestSet => Sets.OrderBy(s => s.Input.Kind == SetKind.Warmup)
        .ThenByDescending(s => s.Input.Values.Load)
        .ThenByDescending(s => s.Input.Values.Reps)
        .ThenByDescending(s => s.Input.Values.DistanceMeters)
        .ThenByDescending(s => s.Input.Values.DurationMs).First();

    // A replacement counts for the exercise actually performed. Two machines used
    // during the same workout have different performance details.
    public static ExerciseResult[] History(IEnumerable<Workout> workouts, Guid exerciseId, Guid? optionId = null) =>
        workouts.OrderByDescending(w => w.PerformedOn).ThenByDescending(w => w.StartedAt)
            .SelectMany(workout => workout.Sets
                .Where(s => s.Option.ExerciseId == exerciseId && (optionId is null || s.Option.OptionId == optionId))
                .GroupBy(s => s.Option.OptionId)
                .Select(g => new ExerciseResult(workout, g.First().Option, g.ToArray()))).ToArray();

    public static ProgressPoint[] Progress(IEnumerable<ExerciseResult> records, Guid optionId, Side side) =>
        Metrics.Series(records.Where(r => r.Option.OptionId == optionId)
                .OrderBy(r => r.Workout.StartedAt).Select(r => r.Workout), optionId, side)
            .Where(p => p.WorkSets > 0).ToArray();
}
