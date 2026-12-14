using MyGym.Core;

namespace MyGym.Application;

public static class MembershipRules
{
    public static bool AreasValid(EntryArea areas) => areas != EntryArea.None && (areas & ~EntryArea.All) == 0;

    public static bool Covers(EntryArea offered, EntryArea area) => area is EntryArea.Fitness or EntryArea.Hyrox or
        EntryArea.CrossFit or EntryArea.FightZone or EntryArea.RecoveryRoom && (offered & area) == area;

    public static void Validate(MembershipProduct product) => Rules.Require(product.Id != Guid.Empty &&
        product.Code is { Length: >= 1 and <= 48 } && product.Code.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') &&
        product.Name is { Length: >= 1 and <= 120 } && !string.IsNullOrWhiteSpace(product.Name) && AreasValid(product.Areas) &&
        product.PriceCents >= 0 && product.Duration > 0 && Enum.IsDefined(product.TermUnit) &&
        (product.Kind == EntitlementKind.Count && product.Entries > 0 || product.Kind == EntitlementKind.Time && product.Entries is null),
        ErrorCode.Validation, "InvalidMembershipProduct");

    public static (DateTimeOffset From, DateTimeOffset Until) Validity(DateOnly start, int duration,
        MembershipTermUnit unit, string zoneId)
    {
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
            var end = unit == MembershipTermUnit.Months ? start.AddMonths(duration) : start.AddDays(duration);
            return (AtStartOfDay(start, zone), AtStartOfDay(end, zone));
        }
        catch (ArgumentException)
        {
            throw new GymException(ErrorCode.Validation, "InvalidMembershipDates");
        }
    }

    private static DateTimeOffset AtStartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(1);
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }
}
