using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Api;

internal static class TrainingEndpoints
{
    internal static void MapTraining(this RouteGroupBuilder api)
    {
        var training = api.MapGroup("").RequireAuthorization();
        training.MapGet("/me/progress", (DemoService data, CancellationToken ct) => data.GetProfileProgressAsync(ct));
        var owner = training.MapGroup("/users/{ownerId:guid}");
        owner.MapGet("/plans", (Guid ownerId, DemoService data, CancellationToken ct) => data.GetPlansAsync(ownerId, ct));
        owner.MapGet("/plan-overview", (Guid ownerId, Guid gymId, DemoService data, CancellationToken ct) =>
            data.GetPlanOverviewAsync(ownerId, gymId, ct));
        owner.MapPost("/plans", (Guid ownerId, PlanEdit body, HttpRequest request, DemoService data, CancellationToken ct) =>
        {
            Rules.Require(body.OwnerId == ownerId && body.Id is null, ErrorCode.Validation, "InvalidPlan");
            return data.SavePlanAsync(body, PlanOperation(request), ct);
        });
        training.MapPost("/plans/{planId:guid}/versions",
            (Guid planId, PlanEdit body, HttpRequest request, DemoService data, CancellationToken ct) =>
            {
                Rules.Require(body.Id == planId && request.Headers.IfMatch.ToString() == $"\"{body.Version}\"",
                    ErrorCode.Validation, "InvalidPlan");
                return data.SavePlanAsync(body, PlanOperation(request), ct);
            });
        training.MapPost("/plans/{planId:guid}/assignments",
            (Guid planId, AssignPlanBody body, HttpRequest request, DemoService data, CancellationToken ct) =>
                data.AssignPlanAsync(planId, body.VersionId, body.ClientId, PlanOperation(request), ct));
        training.MapPost("/plans/{planId:guid}/archive", async (Guid planId, HttpRequest request, DemoService data, CancellationToken ct) =>
        {
            var header = request.Headers.IfMatch.ToString();
            var valid = int.TryParse(header.Trim('"'), out var version) && header == $"\"{version}\"";
            Rules.Require(valid, ErrorCode.Validation, "InvalidPlan");
            await data.ArchivePlanAsync(planId, version, PlanOperation(request), ct);
            return Results.NoContent();
        });
        training.MapPost("/plan-assignments/{assignmentId:guid}/personal-copies",
            (Guid assignmentId, HttpRequest request, DemoService data, CancellationToken ct) =>
                data.CopyAssignedPlanAsync(assignmentId, PlanOperation(request), ct));
        owner.MapGet("/workout-access", async (Guid ownerId, Guid gymId, DemoService data, CancellationToken ct) =>
        {
            await data.AuthorizeWorkoutAsync(ownerId, gymId, ct);
            return Results.NoContent();
        });
        owner.MapGet("/workouts", (Guid ownerId, Guid? gymId, Guid? exerciseId, Guid? optionId,
            DateOnly? from, DateOnly? to, int? offset, int? limit, DemoService data, CancellationToken ct) =>
            data.GetHistoryAsync(new(ownerId, gymId, exerciseId, optionId, from, to, offset ?? 0, limit ?? 100), ct));
        owner.MapGet("/exercise-notes/{exerciseId:guid}/{optionId:guid}", async (
            Guid ownerId, Guid exerciseId, Guid optionId, DemoService data, CancellationToken ct) =>
        {
            var note = await data.GetExerciseNoteAsync(ownerId, exerciseId, optionId, ct);
            return string.IsNullOrWhiteSpace(note) ? Results.NoContent() : Results.Json(note);
        });
        owner.MapPut("/exercise-notes/{exerciseId:guid}/{optionId:guid}", async (
            Guid ownerId, Guid exerciseId, Guid optionId, ExerciseNoteBody body, DemoService data, CancellationToken ct) =>
        {
            await data.SaveExerciseNoteAsync(ownerId, exerciseId, optionId, body.Note ?? "", ct);
            return Results.NoContent();
        });

        training.MapGet("/workouts/{workoutId:guid}", (Guid workoutId, DemoService data, CancellationToken ct) =>
            data.GetWorkoutAsync(workoutId, ct));
        training.MapPost("/workouts/{workoutId:guid}/plan", (Guid workoutId, HttpRequest request, DemoService data, CancellationToken ct) =>
            data.CreateFromWorkoutAsync(workoutId, PlanOperation(request), ct));
        training.MapPost("/workouts/complete", (SwitchRequest body, HttpRequest request, DemoService data, CancellationToken ct) =>
            FinishAsync(body, request, data, ct, switchGym: false));
        training.MapPost("/me/finish-workout-and-switch-gym", (SwitchRequest body, HttpRequest request, DemoService data, CancellationToken ct) =>
            FinishAsync(body, request, data, ct, switchGym: true));

        training.MapGet("/gyms/{gymId:guid}/exercise-filters", (Guid gymId, string? search, bool? favoritesOnly,
            DemoService data, CancellationToken ct) => data.GetCatalogFiltersAsync(gymId, search ?? "", favoritesOnly ?? false, ct));
        training.MapGet("/gyms/{gymId:guid}/exercises", (Guid gymId, string? search, string? muscle, CatalogScope? scope,
            Availability? availability, int? offset, int? limit, bool? cardio, Guid? equipmentId, bool? ownOnly,
            bool? descending, string? targetGroup, string? focus, DemoService data, CancellationToken ct) =>
        {
            Rules.Require((scope is null || Enum.IsDefined(scope.Value)) &&
                (availability is null || Enum.IsDefined(availability.Value)), ErrorCode.Validation, "Validation");
            return data.SearchExercisesAsync(new(gymId, search ?? "", muscle, scope ?? CatalogScope.Gym, availability,
                offset ?? 0, limit ?? 50, cardio, equipmentId, ownOnly ?? false, descending ?? false, targetGroup, focus), ct);
        });
        training.MapGet("/exercises/{exerciseId:guid}", (Guid exerciseId, Guid gymId, DemoService data, CancellationToken ct) =>
            data.GetExerciseAsync(gymId, exerciseId, ct));
        training.MapGet("/gyms/{gymId:guid}/equipment", (Guid gymId, DemoService data, CancellationToken ct) =>
            data.GetEquipmentAsync(gymId, ct));
        training.MapPut("/me/favorites/exercise/{exerciseId:guid}", async (
            Guid exerciseId, FavoriteExerciseBody body, DemoService data, CancellationToken ct) =>
        {
            Rules.Require(body.Favorite.HasValue, ErrorCode.Validation, "InvalidExercise");
            await data.SetExerciseFavoriteAsync(body.GymId, exerciseId, body.Favorite.GetValueOrDefault(), ct);
            return Results.NoContent();
        });
        training.MapPost("/me/exercises", (PersonalExerciseBody body, DemoService data, CancellationToken ct) =>
        {
            Rules.Require(body.Scheme.HasValue, ErrorCode.Validation, "InvalidExercise");
            return data.CreatePersonalExerciseAsync(body.GymId, body.Name ?? "", body.Instructions ?? "",
                body.Muscle ?? "", body.Scheme.GetValueOrDefault(), ct);
        });
        training.MapGet("/gyms/{gymId:guid}/execution-options/alternatives", (
            Guid gymId, Guid exerciseId, Guid optionId, DemoService data, CancellationToken ct) =>
            data.GetAlternativesAsync(gymId, exerciseId, optionId, ct));
    }

    private static Task<SwitchReceipt> FinishAsync(SwitchRequest body, HttpRequest request, DemoService data,
        CancellationToken ct, bool switchGym)
    {
        Rules.Require(body.OperationId != Guid.Empty && body.Finish is { Submitted: true } finish &&
            finish.TargetGymId.HasValue == switchGym && Guid.TryParse(request.Headers["Idempotency-Key"], out var key) &&
            key == body.OperationId, ErrorCode.Validation, "OperationConflict");
        return data.SwitchAsync(body, ct);
    }

    private static Guid PlanOperation(HttpRequest request)
    {
        var valid = Guid.TryParse(request.Headers["Idempotency-Key"], out var id);
        Rules.Require(valid && id != Guid.Empty, ErrorCode.Validation, "OperationConflict");
        return id;
    }

    private sealed record ExerciseNoteBody(string? Note);
    private sealed record FavoriteExerciseBody(Guid GymId, bool? Favorite);
    private sealed record PersonalExerciseBody(Guid GymId, string? Name, string? Instructions, string? Muscle,
        MeasurementScheme? Scheme);
    private sealed record AssignPlanBody(Guid VersionId, Guid ClientId);
}
