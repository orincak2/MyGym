using System.Globalization;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Api;

internal static class AccountContextEndpoints
{
    internal static void MapAccountContext(this RouteGroupBuilder api)
    {
        var user = api.MapGroup("").RequireAuthorization();
        user.MapGet("/gyms", SearchGymsAsync);
        user.MapPost("/gyms/{gymId:guid}/access-requests", (Guid gymId, DemoService data, CancellationToken ct) =>
            data.RequestAccessAsync(gymId, ct));
        user.MapPut("/me/favorites/gym/{gymId:guid}", async (Guid gymId, FavoriteBody body, DemoService data, CancellationToken ct) =>
        {
            await data.SetGymFavoriteAsync(gymId, body.Favorite, ct);
            return Results.NoContent();
        });
        user.MapPut("/me/active-gym", (SwitchRequest body, HttpRequest request, DemoService data, CancellationToken ct) =>
        {
            Rules.Require(body.Finish is null, ErrorCode.NotConfigured, "ServerFeatureNotConfigured");
            Rules.Require(body.OperationId != Guid.Empty && Guid.TryParse(request.Headers["Idempotency-Key"], out var key) &&
                key == body.OperationId, ErrorCode.Validation, "OperationConflict");
            return data.SwitchAsync(body, ct);
        });
        user.MapGet("/operations/{id:guid}", async (Guid id, DemoService data, CancellationToken ct) =>
            await data.FindOperationAsync(id, ct) ?? throw new GymException(ErrorCode.NotFound, "NotFound"));
        user.MapGet("/gyms/{gymId:guid}/theme", (Guid gymId, DemoService data, CancellationToken ct) => data.GetThemeAsync(gymId, ct));
        user.MapPut("/gyms/{gymId:guid}/theme", (Guid gymId, GymTheme body, HttpRequest request, DemoService data, CancellationToken ct) =>
        {
            Rules.Require(body.GymId == gymId && request.Headers.IfMatch.ToString() == $"\"{body.Version}\"",
                ErrorCode.Validation, "InvalidTheme");
            var validKey = Guid.TryParse(request.Headers["Idempotency-Key"], out var key);
            Rules.Require(validKey && key != Guid.Empty, ErrorCode.Validation, "OperationConflict");
            return data.SaveThemeAsync(body, key, ct);
        });

        user.MapGet("/me/bookings", (DemoService data, CancellationToken ct) => data.GetBookingsAsync(ct));
        user.MapGet("/coaching/clients", (DemoService data, CancellationToken ct) => data.GetCoachingAsync(ct));
        user.MapGet("/me/notifications", (DemoService data, CancellationToken ct) => data.GetInboxAsync(ct));
        user.MapPost("/me/notifications/{messageId:guid}/read", async (Guid messageId, DemoService data, CancellationToken ct) =>
        {
            await data.MarkReadAsync(messageId, ct);
            return Results.NoContent();
        });
    }

    private static async Task<Gym[]> SearchGymsAsync(string? search, DemoService data, IConfiguration configuration, CancellationToken ct)
    {
        var gyms = await data.SearchGymsAsync(search ?? "", ct);
        var announcements = configuration.GetSection("MyGym:GymAnnouncements");
        var locations = configuration.GetSection("MyGym:GymLocations");
        return gyms.Select(gym =>
        {
            if (gym.Access != AccessStatus.Approved)
                return gym;

            var key = gym.Id.ToString("D");
            var location = locations.GetSection(key);
            if (double.TryParse(location["Latitude"], CultureInfo.InvariantCulture, out var latitude) &&
                double.TryParse(location["Longitude"], CultureInfo.InvariantCulture, out var longitude))
            {
                var coordinates = new GymCoordinates(latitude, longitude);
                if (EntryProximity.IsValid(coordinates))
                    gym = gym with { Coordinates = coordinates };
            }

            var notice = announcements.GetSection(key);
            var title = notice["Title"]?.Trim();
            if (string.IsNullOrEmpty(title))
                return gym;

            var imageOnly = bool.TryParse(notice["ImageOnly"], out var configuredImageOnly) && configuredImageOnly;
            return gym with { Announcement = new(title, notice["Message"]?.Trim(), notice["ImageUrl"]?.Trim(), imageOnly) };
        }).ToArray();
    }

    private sealed record FavoriteBody(bool Favorite);
}
