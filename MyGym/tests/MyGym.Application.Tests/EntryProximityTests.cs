using MyGym.Application;
using MyGym.Core;

namespace MyGym.Application.Tests;

public sealed class EntryProximityTests
{
    [Theory]
    [InlineData(.0017, 10, true)]
    [InlineData(.0019, 10, false)]
    [InlineData(.0001, 500, false)]
    public void The_200_meter_radius_requires_a_usable_location(double latitudeDelta, double accuracy, bool expected) =>
        Assert.Equal(expected, EntryProximity.IsNearby(new(48, 17), new(48 + latitudeDelta, 17), accuracy));

    [Fact]
    public void A_confirmed_visit_on_the_gyms_local_day_blocks_the_entry_offer()
    {
        var gym = new Gym(Guid.NewGuid(), "Fitko", "Europe/Bratislava", "", "mygym",
            AccessStatus.Approved, Permission.None, false, false);
        var now = new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);
        var entered = new DateTimeOffset(2026, 12, 6, 23, 5, 0, TimeSpan.Zero);
        var visit = new Visit(Guid.NewGuid(), gym.Id, Guid.NewGuid(), gym.Name, gym.TimeZoneId,
            entered, entered.AddMinutes(40), entered.AddMinutes(40), ExitSource.Manual, 2);

        Assert.False(EntryProximity.MayOffer(gym, [visit], now));
        Assert.True(EntryProximity.MayOffer(gym, [visit], now.AddDays(1)));
        Assert.False(EntryProximity.MayOffer(gym, [visit with { ClosedAt = null }], now.AddDays(1)));
        Assert.True(EntryProximity.MayOffer(gym, [visit with { GymId = Guid.NewGuid() }], now));
    }
}
