using MyGym.Core;

namespace MyGym.Application;

public static class EntryProximity
{
    public const double RadiusMeters = 200;

    public static bool MayOffer(Gym gym, IEnumerable<Visit> visits, DateTimeOffset now)
    {
        var today = Rules.LocalDate(now, gym.TimeZoneId);
        return !visits.Any(visit => visit.GymId == gym.Id &&
            (visit.ClosedAt is null || Rules.LocalDate(visit.EnteredAt, gym.TimeZoneId) == today));
    }

    public static bool IsValid(GymCoordinates coordinates) =>
        coordinates.Latitude is >= -90 and <= 90 && coordinates.Longitude is >= -180 and <= 180;

    public static bool IsNearby(GymCoordinates gym, GymCoordinates position, double? accuracyMeters)
    {
        if (!IsValid(gym) || !IsValid(position) || accuracyMeters is < 0 or > RadiusMeters)
            return false;

        const double radians = Math.PI / 180;
        const double earthRadius = 6_371_008.8;
        var deltaLatitude = Math.Sin((position.Latitude - gym.Latitude) * radians / 2);
        var deltaLongitude = Math.Sin((position.Longitude - gym.Longitude) * radians / 2);
        var haversine = deltaLatitude * deltaLatitude + deltaLongitude * deltaLongitude *
            Math.Cos(gym.Latitude * radians) * Math.Cos(position.Latitude * radians);
        var distance = 2 * earthRadius * Math.Asin(Math.Sqrt(Math.Clamp(haversine, 0, 1)));
        return distance <= RadiusMeters;
    }
}
