using MyGym.Core;

namespace MyGym.Application;

public static class Rules
{
    public static void Require(bool condition, ErrorCode code, string key)
    {
        if (!condition)
            throw new GymException(code, key);
    }

    public static bool CanManage(Permission permissions, Permission permission) =>
        (permissions & (Permission.Admin | permission)) != 0;

    public static bool CanReadWorkout(Guid actor, Guid owner, bool activeAssignment) =>
        actor == owner || activeAssignment;

    public static DateOnly LocalDate(DateTimeOffset instant, string zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(instant, zone).DateTime);

    public static GymOpeningInterval[]? OpeningHoursOn(Gym gym, DateOnly localDay)
    {
        var week = gym.WeeklyOpeningHours;
        if (week is null || week.Any(interval => interval is null || interval.DayOfWeek is < 1 or > 7 ||
            interval.StartMinute < 0 || interval.EndMinute > 1440 || interval.StartMinute >= interval.EndMinute))
            return null;

        var day = localDay.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)localDay.DayOfWeek;
        var hours = new List<GymOpeningInterval>();
        foreach (var interval in week.Where(interval => interval.DayOfWeek == day).OrderBy(interval => interval.StartMinute))
        {
            if (hours.Count == 0 || hours[^1].EndMinute < interval.StartMinute)
                hours.Add(interval);
            else if (hours[^1].EndMinute < interval.EndMinute)
                hours[^1] = hours[^1] with { EndMinute = interval.EndMinute };
        }
        return hours.ToArray();
    }

    public static void CheckVersion(int expected, int current) =>
        Require(expected == current, ErrorCode.Conflict, "VersionConflict");

    public static int Grams(decimal kilograms) =>
        checked((int)Math.Round(kilograms * 1000, MidpointRounding.AwayFromZero));

    public static long Milliseconds(decimal seconds) =>
        checked((long)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero));

    public static ApprovalReason BookingReasons(Slot slot, RequestKind kind, int points, DateTimeOffset now)
    {
        Require(!slot.Cancelled && now < slot.Start, ErrorCode.Conflict, "SlotClosed");
        var full = slot.Held >= slot.Capacity;
        Require(!full || slot.Kind == SlotKind.Group && slot.TrainerId.HasValue && kind == RequestKind.OverCapacity,
            ErrorCode.CapacityChanged, "SlotFull");
        Require(full || kind == RequestKind.Normal, ErrorCode.CapacityChanged, "SlotChanged");
        return (full ? ApprovalReason.Capacity : ApprovalReason.None) |
            (points >= slot.PenaltyThreshold ? ApprovalReason.PenaltyThreshold : ApprovalReason.None);
    }

    public static bool LateCancellation(DateTimeOffset now, DateTimeOffset deadline, bool rescheduled) =>
        now > deadline && !rescheduled;

    public static bool IsPenaltyInWindow(DateTimeOffset timestamp, DateTimeOffset now) =>
        timestamp >= now.AddDays(-90) && timestamp < now;

    public static void ValidateSet(OptionSnapshot option, SetInput input)
    {
        Require(Enum.IsDefined(input.Kind) && Enum.IsDefined(input.Side) &&
            (input.RpeHalfPoints is null or >= 2 and <= 20), ErrorCode.Validation, "InvalidSet");
        Require(input.Side != Side.SharedDumbbells || option.DefaultSide == Side.SharedDumbbells,
            ErrorCode.Validation, "InvalidSide");

        ValidateMeasurements(option, input.Values);
        var parts = input.DropParts ?? [];
        Require(input.Kind == SetKind.Drop ? parts.Length > 0 : parts.Length == 0,
            ErrorCode.Validation, "InvalidDrop");
        foreach (var part in parts)
            ValidateMeasurements(option, part);
    }

    private static void ValidateMeasurements(OptionSnapshot option, Measurements v)
    {
        var strength = option.Scheme is MeasurementScheme.ExternalLoad or MeasurementScheme.Bodyweight or MeasurementScheme.Assisted;
        var timed = option.Scheme is MeasurementScheme.Duration or MeasurementScheme.Cardio;
        var cardio = option.Scheme == MeasurementScheme.Cardio;
        var valid = (strength ? v.Reps > 0 : !v.Reps.HasValue) &&
            (timed ? v.DurationMs > 0 : !v.DurationMs.HasValue) &&
            (option.Scheme == MeasurementScheme.ExternalLoad ? v.Load >= 0 :
                option.Scheme == MeasurementScheme.Bodyweight ? v.Load is null or >= 0 : v.Load is null) &&
            (option.Scheme == MeasurementScheme.Assisted ? v.AssistanceGrams >= 0 : v.AssistanceGrams is null) &&
            (cardio ? v.DistanceMeters is null or > 0 : v.DistanceMeters is null) &&
            (cardio || v.InclinePercent is null && v.ResistanceLevel is null) &&
            v.ResistanceLevel is null or >= 0;
        Require(valid, ErrorCode.Validation, "InvalidMeasurements");
    }

    public static void ValidatePlan(PlanDocument document, bool assigned)
    {
        Require(!string.IsNullOrWhiteSpace(document.Name) && document.Days.Length > 0 &&
            document.Days.All(day => !string.IsNullOrWhiteSpace(day.Name)) &&
            document.Days.Select(d => d.Id).Distinct().Count() == document.Days.Length,
            ErrorCode.Validation, "InvalidPlan");

        foreach (var day in document.Days)
        {
            Require(!assigned || day.Items.Length > 0, ErrorCode.Validation, "InvalidPlan");
            Require(day.Items.Select(item => item.Id).Distinct().Count() == day.Items.Length,
                ErrorCode.Validation, "InvalidPlan");
            foreach (var item in day.Items)
            {
                Require(item.DefaultRestSeconds is null or >= 0 and <= 7200 && item.Note is not { Length: > 400 },
                    ErrorCode.Validation, "InvalidPrescription");
                Require(item.Alternatives.Length <= 2 &&
                    item.Alternatives.All(alt => alt.Option.OptionId != item.Option.OptionId) &&
                    item.Alternatives.Select(alt => alt.Option.OptionId).Distinct().Count() == item.Alternatives.Length,
                    ErrorCode.Validation, "InvalidAlternatives");
                Require(!assigned || item.Targets.Length > 0, ErrorCode.Validation, "MissingPrescription");
                foreach (var target in item.Targets)
                    ValidateTarget(item.Option, target, assigned);
                foreach (var alternative in item.Alternatives)
                    foreach (var target in alternative.Targets)
                        ValidateTarget(alternative.Option, target, false);
            }
        }
    }

    private static void ValidateTarget(OptionSnapshot option, SetTarget set, bool required)
    {
        var scheme = option.Scheme;
        Require(Enum.IsDefined(set.Kind) && set.RpeHalfPoints is null or >= 2 and <= 20 &&
            set.Note is not { Length: > 260 } && (set.Kind == SetKind.Drop || set.DropParts is not { Length: > 0 }),
            ErrorCode.Validation, "InvalidPrescription");
        foreach (var part in set.DropParts ?? [])
            ValidateMeasurements(option, part);
        Require(
            ValidTarget(set.Reps, scheme is MeasurementScheme.ExternalLoad or MeasurementScheme.Assisted
                or MeasurementScheme.Bodyweight, required, true, true) &&
            ValidTarget(set.Load, scheme is MeasurementScheme.ExternalLoad or MeasurementScheme.Bodyweight,
                required && scheme == MeasurementScheme.ExternalLoad, false, option.Unit == LoadUnit.Level) &&
            ValidTarget(set.Assistance, scheme == MeasurementScheme.Assisted, required, false, false) &&
            ValidTarget(set.Seconds, scheme is MeasurementScheme.Duration or MeasurementScheme.Cardio, required, true, false) &&
            ValidTarget(set.Kilometers, scheme == MeasurementScheme.Cardio, false, true, false) &&
            set.RestSeconds is null or >= 0 and <= 7200 && set.IntermediateRestSeconds is null or >= 0 and <= 7200,
            ErrorCode.Validation, "InvalidPrescription");
    }

    private static bool ValidTarget(Target? value, bool accepted, bool required, bool positive, bool integer)
    {
        if (!accepted)
            return value is null;
        if (value is null)
            return !required;
        return (positive ? value.Min > 0 : value.Min >= 0) && value.Max >= value.Min &&
            (!integer || decimal.Truncate(value.Min) == value.Min && decimal.Truncate(value.Max) == value.Max);
    }

    public static OptionSnapshot Snapshot(ExecutionOption option) =>
        new(option.ExerciseId, option.Id, option.ExerciseName, option.EquipmentName,
            option.Unit, option.Scheme, option.DefaultSide, option.GymId);
}
