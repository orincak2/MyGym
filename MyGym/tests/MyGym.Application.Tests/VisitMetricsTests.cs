using MyGym.Application;
using MyGym.Core;

namespace MyGym.Application.Tests;

public sealed class VisitMetricsTests
{
    private const string Zone = "Europe/Bratislava";

    [Fact]
    public void Week_has_seven_local_days_starting_on_monday_even_across_months()
    {
        var visits = new[]
        {
            Entry(2026, 11, 29, 21),
            Entry(2026, 11, 29, 23),
            Entry(2026, 11, 30, 11),
            Entry(2026, 12, 1, 21),
            Entry(2026, 12, 3, 10)
        };
        var week = Metrics.VisitBuckets(visits, new(2026, 12, 2), Zone, monthly: false);

        Assert.Equal(7, week.Length);
        Assert.Equal(new DateOnly(2026, 11, 30), week[0].Start);
        Assert.Equal(new DateOnly(2026, 12, 6), week[^1].End);
        Assert.Equal([2, 1, 0, 0, 0, 0, 0], week.Select(day => day.Entries));
    }

    [Theory]
    [InlineData(2026, 2, 28, 4)]
    [InlineData(2028, 2, 29, 5)]
    [InlineData(2026, 4, 30, 5)]
    [InlineData(2026, 12, 31, 5)]
    public void Month_uses_seven_day_intervals_and_caps_the_last_at_month_end(int year, int month, int days, int count)
    {
        var buckets = Metrics.VisitBuckets([], new(year, month, 1), Zone, monthly: true);

        Assert.Equal(count, buckets.Length);
        Assert.Equal(new DateOnly(year, month, 1), buckets[0].Start);
        Assert.Equal(new DateOnly(year, month, 7), buckets[0].End);
        Assert.Equal(new DateOnly(year, month, days), buckets[^1].End);
        Assert.All(buckets, bucket => Assert.Equal(0, bucket.Days));
    }

    [Fact]
    public void Month_counts_repeat_entries_once_per_local_day_for_the_bar_height()
    {
        var visits = new[]
        {
            Entry(2026, 11, 30, 23),
            Entry(2026, 12, 1, 14),
            Entry(2026, 12, 7, 22),
            Entry(2026, 12, 7, 23),
            Entry(2026, 12, 31, 14),
            Entry(2026, 12, 31, 23)
        };
        var buckets = Metrics.VisitBuckets(visits, new(2026, 12, 31), Zone, monthly: true);

        Assert.Equal([3, 1, 0, 0, 1], buckets.Select(bucket => bucket.Entries));
        Assert.Equal([2, 1, 0, 0, 1], buckets.Select(bucket => bucket.Days));
    }

    private static Visit Entry(int year, int month, int day, int hour) =>
        new(Guid.Empty, Guid.Empty, Guid.Empty, "Fitko", Zone,
            new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero), null, null, ExitSource.Open, 1);
}
