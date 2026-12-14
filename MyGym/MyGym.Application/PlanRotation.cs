using MyGym.Core;

namespace MyGym.Application;

public sealed record PlanWorkout(Guid PlanId, DateOnly PerformedOn, DateTimeOffset? StartedAt);

public static class PlanRotation
{
    public const int DaysOfActivity = 42;
    private const int WorkoutLimit = 12;
    private const int NewPlanDays = 14;

    public static PlanDay? DayForGym(Plan plan, Guid gymId) => plan.Archived ? null :
        plan.Document.Days.FirstOrDefault(day => day.Items.Length > 0 &&
            day.Items.All(item => item.Option.GymId is null || item.Option.GymId == gymId));

    public static Guid? Choose(IReadOnlyDictionary<Guid, DateTimeOffset?> candidates, IEnumerable<PlanWorkout> recent,
        IReadOnlyDictionary<Guid, DateOnly> lastWorkouts, DateOnly today, DateTimeOffset now, bool assigned = false)
    {
        var firstDay = today.AddDays(1 - DaysOfActivity);
        var next = recent.Where(workout => candidates.ContainsKey(workout.PlanId) &&
                workout.PerformedOn >= firstDay && workout.PerformedOn <= today)
            .OrderByDescending(workout => workout.PerformedOn)
            .ThenByDescending(workout => workout.StartedAt)
            .ThenByDescending(workout => workout.PlanId)
            .Take(WorkoutLimit)
            .DistinctBy(workout => workout.PlanId)
            .LastOrDefault();
        if (next is not null)
            return next.PlanId;

        var freshSince = now.AddDays(-NewPlanDays);
        var fallback = candidates.Where(plan => assigned || (plan.Value >= freshSince && plan.Value <= now &&
                !lastWorkouts.ContainsKey(plan.Key)))
            .OrderByDescending(plan => plan.Value)
            .ThenBy(plan => plan.Key)
            .Select(plan => (Guid?)plan.Key)
            .FirstOrDefault();
        return fallback ?? candidates.Keys.Order().Select(id => (Guid?)id).FirstOrDefault();
    }
}
