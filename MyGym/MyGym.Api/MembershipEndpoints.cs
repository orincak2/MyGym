using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Api;

internal static class MembershipEndpoints
{
    internal static void MapMemberships(this RouteGroupBuilder api, bool development)
    {
        var user = api.MapGroup("").RequireAuthorization();
        user.MapGet("/me/memberships", (Guid gymId, DemoService data, CancellationToken ct) => data.GetMembershipsAsync(gymId, ct));
        user.MapGet("/me/visits", (Guid gymId, DemoService data, CancellationToken ct) => data.GetVisitsAsync(gymId, ct));

        var gym = user.MapGroup("/gyms/{gymId:guid}");
        gym.MapGet("/membership-products", (Guid gymId, DemoService data, CancellationToken ct) => data.GetMembershipProductsAsync(gymId, ct));
        gym.MapPut("/membership-products", (Guid gymId, MembershipProduct product, DemoService data, CancellationToken ct) =>
            data.SaveMembershipProductAsync(gymId, product, ct));
        gym.MapGet("/membership-records", (Guid gymId, string? search, DemoService data, CancellationToken ct) =>
            data.FindMembersAsync(gymId, search ?? "", ct));
        gym.MapPost("/membership-links", async (Guid gymId, MembershipLink body, DemoService data, CancellationToken ct) =>
        {
            await data.PairMembershipAsync(gymId, body.MemberId, body.Email, ct);
            return Results.NoContent();
        });
        gym.MapPost("/memberships", (Guid gymId, MembershipIssue body, DemoService data, CancellationToken ct) =>
            data.IssueMembershipAsync(gymId, body, ct));
        gym.MapPost("/memberships/{id:guid}/revoke", async (Guid gymId, Guid id, Revocation body, DemoService data, CancellationToken ct) =>
        {
            await data.RevokeMembershipAsync(gymId, id, body.Reason, ct);
            return Results.NoContent();
        });
        gym.MapGet("/permission-grants", (Guid gymId, DemoService data, CancellationToken ct) => data.GetGrantsAsync(gymId, ct));
        gym.MapPut("/permission-grants/{userId:guid}", async (Guid gymId, Guid userId, PermissionGrant body, DemoService data, CancellationToken ct) =>
        {
            await data.SetGrantAsync(gymId, userId, body.Permissions, ct);
            return Results.NoContent();
        });

        gym.MapGet("/entry-partners", (Guid gymId, DemoService data, CancellationToken ct) => data.GetEntryPartnersAsync(gymId, ct));
        gym.MapGet("/entry-partners/{partner:int}", async (Guid gymId, int partner, DemoService data, CancellationToken ct) =>
            await data.GetEntryPartnerSettingsAsync(gymId, (EntryPartner)partner, ct) ??
                throw new GymException(ErrorCode.NotFound, "EntryPartnerNotConfigured"));
        gym.MapPut("/entry-partners/{partner:int}", async (Guid gymId, int partner, EntryPartnerSettings body, DemoService data, CancellationToken ct) =>
        {
            await data.SaveEntryPartnerAsync(gymId, (EntryPartner)partner, body, ct);
            return Results.NoContent();
        });
        gym.MapPost("/partner-entries", (Guid gymId, PartnerEntryConfirmation body, DemoService data, CancellationToken ct) =>
            data.ConfirmPartnerEntryAsync(gymId, body, ct));
        gym.MapGet("/entry-areas", (Guid gymId, DemoService data, CancellationToken ct) => data.GetEntryAreasAsync(gymId, ct));
        gym.MapPut("/entry-areas", async (Guid gymId, GymEntryArea[] body, DemoService data, CancellationToken ct) =>
        {
            await data.SaveEntryAreasAsync(gymId, body, ct);
            return Results.NoContent();
        });

        gym.MapPost("/entry-passes", (Guid gymId, EntryPassRequest body, DemoService data, CancellationToken ct) =>
            data.IssueEntryPassAsync(gymId, body.EntitlementId, demo: development, ct));
        gym.MapPost("/entry-passes/{id:guid}/confirm", (Guid gymId, Guid id, EntryConfirmation body, DemoService data, CancellationToken ct) =>
            data.ConfirmMembershipEntryAsync(gymId, id, body, ct));
        gym.MapGet("/visits", (Guid gymId, DemoService data, CancellationToken ct) => data.GetGymVisitsAsync(gymId, ct));
        gym.MapPost("/exit-passes/{id:guid}/confirm", (Guid gymId, Guid id, EntryEvent body, DemoService data, CancellationToken ct) =>
            data.ConfirmReaderExitAsync(gymId, id, body.OperationId, ct));

        user.MapPost("/visits/{visitId:guid}/exit-pass", (Guid visitId, DemoService data, CancellationToken ct) =>
            data.IssueExitPassAsync(visitId, ct));
        user.MapPost("/visits/{visitId:guid}/manual-exit", async (Guid visitId, DemoService data, CancellationToken ct) =>
        {
            await data.EndVisitAsync(visitId, ct);
            return Results.NoContent();
        });
        user.MapPatch("/visits/{visitId:guid}", async (Guid visitId, VisitCorrection body, DemoService data, CancellationToken ct) =>
        {
            Rules.Require(visitId == body.VisitId, ErrorCode.Validation, "VisitNotFound");
            await data.CorrectVisitAsync(body, ct);
            return Results.NoContent();
        });

        if (development)
        {
            var demo = user.MapGroup("/demo");
            demo.MapPost("/entry-passes/{id:guid}/confirm", (Guid id, EntryEvent body, DemoService data, CancellationToken ct) =>
                data.ConfirmEntryAsync(id, body.OperationId, ct));
            demo.MapPost("/gyms/{gymId:guid}/partner-entries", (Guid gymId, PartnerDemoEntry body, DemoService data, CancellationToken ct) =>
                data.SimulatePartnerEntryAsync(gymId, body, ct));
        }
    }

    private sealed record EntryEvent(Guid OperationId);
    private sealed record EntryPassRequest(Guid EntitlementId);
    private sealed record MembershipLink(Guid MemberId, string Email);
    private sealed record Revocation(string Reason);
    private sealed record PermissionGrant(Permission Permissions);
}
