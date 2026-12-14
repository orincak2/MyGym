using System.Globalization;
using System.Text.Json.Nodes;
using MyGym.Core;

namespace MyGym.Infrastructure.Rest;

public sealed class RestService(ApiClient api, ITokenStore tokens, bool simulateProviders = false) :
    IIdentityService, ISocialSignInService, IGymContextService, IMembershipService, IVisitService, IEntrySimulation, IBookingService, ICatalogService,
    ICatalogAdminService, IPlanService, IWorkoutService, ICoachingService, IDelegatedGymService, INotificationService
{
    private static string Escape(string? text) => Uri.EscapeDataString(text ?? "");

    private static string Query(params (string, object?)[] entries) => "?" + string.Join("&", entries
        .Where(item => item.Item2 is not null).Select(item => item.Item1 + "=" + Escape(item.Item2 switch
        {
            DateTimeOffset time => time.ToString("O", CultureInfo.InvariantCulture),
            DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
            _ => item.Item2?.ToString()
        })));

    private Task<T> Get<T>(string path, CancellationToken ct) => api.SendAsync<T>(HttpMethod.Get, path, null, true, null, null, ct);

    private Task<T> Send<T>(HttpMethod verb, string path, string? body, CancellationToken ct,
        int? version = null, Guid? id = null, bool auth = true) =>
        api.SendAsync<T>(verb, path, body, auth, id ?? Guid.NewGuid(), version, ct);

    private Task<T> Post<T>(string path, JsonObject data, CancellationToken ct, int? version = null) =>
        Send<T>(HttpMethod.Post, path, data.ToJsonString(), ct, version);

    private Task<T> Put<T>(string path, JsonObject data, CancellationToken ct, int? version = null) =>
        Send<T>(HttpMethod.Put, path, data.ToJsonString(), ct, version);

    private Task<T> AccountPost<T>(string path, string json, bool auth, CancellationToken ct) =>
        api.SendAsync<T>(HttpMethod.Post, path, json, auth, null, null, ct);

    public async Task<Session?> GetSessionAsync(CancellationToken ct = default)
    {
        if (await tokens.ReadAsync(ct).ConfigureAwait(false) is null)
            return null;
        try { return await Get<Session>("me", ct).ConfigureAwait(false); }
        catch (GymException error) when (error.Code == ErrorCode.Unauthorized) { return null; }
    }

    public async Task<AccountAction> RegisterAsync(Credentials credentials, CancellationToken ct = default)
    {
        var account = await AccountPost<AuthResponse>("auth/register", WireJson.Write(credentials), false, ct)
            .ConfigureAwait(false);
        await tokens.WriteAsync(account.Tokens, ct).ConfigureAwait(false);
        return new("VerificationSent", null);
    }

    public async Task<Session> SignInAsync(Credentials credentials, CancellationToken ct = default)
    {
        var account = await AccountPost<AuthResponse>("auth/login", WireJson.Write(credentials), false, ct)
            .ConfigureAwait(false);
        await tokens.WriteAsync(account.Tokens, ct).ConfigureAwait(false);
        return account.Session;
    }

    public async Task<Session> ProviderSignInAsync(Provider provider, string? credential, CancellationToken ct = default)
    {
        if (simulateProviders && credential is null)
            credential = "mygym-local-demo";
        if (string.IsNullOrWhiteSpace(credential))
            throw new GymException(ErrorCode.NotConfigured, "ProviderNotConfigured");
        var payload = new JsonObject { ["provider"] = provider.ToString().ToLowerInvariant(), ["credential"] = credential };
        var account = await AccountPost<AuthResponse>("auth/provider", payload.ToJsonString(), false, ct)
            .ConfigureAwait(false);
        await tokens.WriteAsync(account.Tokens, ct).ConfigureAwait(false);
        return account.Session;
    }

    public Task<SocialSignInStart> StartSocialAsync(SocialSignInRequest request, bool link, CancellationToken ct = default) =>
        AccountPost<SocialSignInStart>(link ? "auth/social/link/start" : "auth/social/start", WireJson.Write(request), link, ct);

    public async Task CompleteSocialAsync(SocialSignInCompletion request, bool link, CancellationToken ct = default)
    {
        var json = WireJson.Write(request);
        if (link)
        {
            await AccountPost<NoContent>("auth/social/link/complete", json, true, ct).ConfigureAwait(false);
            return;
        }

        var account = await AccountPost<AuthResponse>("auth/social/complete", json, false, ct).ConfigureAwait(false);
        await tokens.WriteAsync(account.Tokens, ct).ConfigureAwait(false);
    }

    public Task<SocialProviderStatus[]> GetSocialProvidersAsync(CancellationToken ct = default) =>
        Get<SocialProviderStatus[]>("auth/social/link/providers", ct);

    public Task<AccountAction> RequestVerificationAsync(CancellationToken ct = default) =>
        AccountPost<AccountAction>("auth/send-verification", "{}", true, ct);

    public Task<AccountAction> ChangeVerificationEmailAsync(string email, CancellationToken ct = default) =>
        AccountPost<AccountAction>("auth/change-verification-email", new JsonObject { ["email"] = email }.ToJsonString(), true, ct);

    public Task VerifyEmailAsync(string code, CancellationToken ct = default) =>
        AccountPost<NoContent>("auth/verify-email", new JsonObject { ["code"] = code }.ToJsonString(), true, ct);

    public Task<AccountAction> RequestPasswordResetAsync(string email, CancellationToken ct = default) =>
        AccountPost<AccountAction>("auth/password-reset", new JsonObject { ["email"] = email }.ToJsonString(), false, ct);

    public Task ResetPasswordAsync(string code, string password, CancellationToken ct = default) =>
        AccountPost<NoContent>("auth/confirm-password-reset",
            new JsonObject { ["code"] = code, ["password"] = password }.ToJsonString(), false, ct);

    public async Task SignOutAsync(CancellationToken ct = default)
    {
        try
        {
            if (await tokens.ReadAsync(ct).ConfigureAwait(false) is not null)
                await AccountPost<NoContent>("auth/logout", "{}", true, ct).ConfigureAwait(false);
        }
        finally { await tokens.ClearAsync(CancellationToken.None).ConfigureAwait(false); }
    }

    public async Task<Gym[]> SearchGymsAsync(string search, CancellationToken ct = default)
    {
        var gyms = await Get<Gym[]>("gyms" + Query(("search", search)), ct).ConfigureAwait(false);
        return gyms.Select(gym => gym.Announcement is { ImageUrl: { } imageUrl } announcement
            ? gym with { Announcement = announcement with { ImageUrl = api.ResolveImageAddress(imageUrl)?.AbsoluteUri } }
            : gym).ToArray();
    }
    public Task<Gym> RequestAccessAsync(Guid gymId, CancellationToken ct = default) =>
        Post<Gym>($"gyms/{gymId}/access-requests", new(), ct);
    public Task SetGymFavoriteAsync(Guid gymId, bool favorite, CancellationToken ct = default) =>
        Put<NoContent>($"me/favorites/gym/{gymId}", new() { ["favorite"] = favorite }, ct);
    public Task<SwitchReceipt> SwitchAsync(SwitchRequest request, CancellationToken ct = default) =>
        request.Finish is null
            ? Send<SwitchReceipt>(HttpMethod.Put, "me/active-gym", WireJson.Write(request), ct, id: request.OperationId)
            : Send<SwitchReceipt>(HttpMethod.Post, request.Finish.TargetGymId is null
                ? "workouts/complete" : "me/finish-workout-and-switch-gym", WireJson.Write(request), ct, id: request.OperationId);
    public async Task<SwitchReceipt?> FindOperationAsync(Guid operationId, CancellationToken ct = default)
    {
        try { return await Get<SwitchReceipt>($"operations/{operationId}", ct).ConfigureAwait(false); }
        catch (GymException error) when (error.Code == ErrorCode.NotFound) { return null; }
    }
    public Task<GymTheme> GetThemeAsync(Guid gymId, CancellationToken ct = default) =>
        Get<GymTheme>($"gyms/{gymId}/theme", ct);
    public Task<Entitlement[]> GetMembershipsAsync(Guid gymId, CancellationToken ct = default) =>
        Get<Entitlement[]>("me/memberships" + Query(("gymId", gymId)), ct);
    public Task<MembershipProduct[]> GetMembershipProductsAsync(Guid gymId, CancellationToken ct = default) =>
        Get<MembershipProduct[]>($"gyms/{gymId}/membership-products", ct);
    public Task<MembershipProduct> SaveMembershipProductAsync(Guid gymId, MembershipProduct product, CancellationToken ct = default) =>
        Send<MembershipProduct>(HttpMethod.Put, $"gyms/{gymId}/membership-products", WireJson.Write(product), ct);
    public Task<Entitlement> IssueMembershipAsync(Guid gymId, MembershipIssue request, CancellationToken ct = default) =>
        Send<Entitlement>(HttpMethod.Post, $"gyms/{gymId}/memberships", WireJson.Write(request), ct, id: request.OperationId);
    public Task<GymEntryArea[]> GetEntryAreasAsync(Guid gymId, CancellationToken ct = default) =>
        Get<GymEntryArea[]>($"gyms/{gymId}/entry-areas", ct);
    public Task SaveEntryAreasAsync(Guid gymId, GymEntryArea[] areas, CancellationToken ct = default) =>
        Send<NoContent>(HttpMethod.Put, $"gyms/{gymId}/entry-areas", WireJson.Write(areas), ct);
    public async Task<EntryPartnerOffer[]> GetEntryPartnersAsync(Guid gymId, CancellationToken ct = default)
    {
        try { return await Get<EntryPartnerOffer[]>($"gyms/{gymId}/entry-partners", ct).ConfigureAwait(false); }
        catch (GymException error) when (error.Code == ErrorCode.NotConfigured) { return []; }
    }
    public async Task<EntryPartnerSettings?> GetEntryPartnerSettingsAsync(Guid gymId, EntryPartner partner, CancellationToken ct = default)
    {
        try { return await Get<EntryPartnerSettings>($"gyms/{gymId}/entry-partners/{(int)partner}", ct).ConfigureAwait(false); }
        catch (GymException error) when (error.Code == ErrorCode.NotFound) { return null; }
    }
    public Task SaveEntryPartnerAsync(Guid gymId, EntryPartner partner, EntryPartnerSettings settings, CancellationToken ct = default) =>
        Send<NoContent>(HttpMethod.Put, $"gyms/{gymId}/entry-partners/{(int)partner}", WireJson.Write(settings), ct);
    public Task<Visit> ConfirmPartnerEntryAsync(Guid gymId, PartnerEntryConfirmation request, CancellationToken ct = default) =>
        Send<Visit>(HttpMethod.Post, $"gyms/{gymId}/partner-entries", WireJson.Write(request), ct, id: request.OperationId);
    public Task<MemberRecord[]> FindMembersAsync(Guid gymId, string search, CancellationToken ct = default) =>
        Get<MemberRecord[]>($"gyms/{gymId}/membership-records" + Query(("search", search)), ct);
    public Task PairMembershipAsync(Guid gymId, Guid memberId, string email, CancellationToken ct = default) =>
        Post<NoContent>($"gyms/{gymId}/membership-links", new() { ["memberId"] = memberId.ToString("D"), ["email"] = email }, ct);
    public Task<EntryPass> IssueEntryPassAsync(Guid gymId, Guid entitlementId, CancellationToken ct = default) =>
        Post<EntryPass>($"gyms/{gymId}/entry-passes", new() { ["entitlementId"] = entitlementId.ToString("D") }, ct);
    public Task<VisitExitPass> IssueExitPassAsync(Guid visitId, CancellationToken ct = default) =>
        Post<VisitExitPass>($"visits/{visitId}/exit-pass", new(), ct);
    public Task<Visit> ConfirmEntryAsync(Guid passId, Guid eventId, CancellationToken ct = default) =>
        Send<Visit>(HttpMethod.Post, $"demo/entry-passes/{passId}/confirm",
            new JsonObject { ["operationId"] = eventId.ToString("D") }.ToJsonString(), ct, id: eventId);
    public Task<Visit> SimulatePartnerEntryAsync(Guid gymId, PartnerDemoEntry request, CancellationToken ct = default) =>
        Send<Visit>(HttpMethod.Post, $"demo/gyms/{gymId}/partner-entries", WireJson.Write(request), ct, id: request.OperationId);
    public Task<Visit[]> GetVisitsAsync(Guid gymId, CancellationToken ct = default) =>
        Get<Visit[]>("me/visits" + Query(("gymId", gymId)), ct);
    public Task EndVisitAsync(Guid visitId, CancellationToken ct = default) =>
        Post<NoContent>($"visits/{visitId}/manual-exit", new(), ct);
    public Task<Visit[]> GetGymVisitsAsync(Guid gymId, CancellationToken ct = default) =>
        Get<Visit[]>($"gyms/{gymId}/visits", ct);
    public Task CorrectVisitAsync(VisitCorrection correction, CancellationToken ct = default) =>
        Send<NoContent>(HttpMethod.Patch, $"visits/{correction.VisitId}", WireJson.Write(correction), ct, correction.Version);
    public Task<Slot[]> GetSlotsAsync(Guid gymId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
        Get<Slot[]>($"gyms/{gymId}/slots" + Query(("from", from), ("to", to)), ct);
    public Task<Slot> GetSlotAsync(Guid slotId, CancellationToken ct = default) => Get<Slot>($"slots/{slotId}", ct);
    public Task<Booking[]> GetBookingsAsync(CancellationToken ct = default) => Get<Booking[]>("me/bookings", ct);
    public Task<Booking[]> GetSlotBookingsAsync(Guid slotId, CancellationToken ct = default) =>
        Get<Booking[]>($"slots/{slotId}/bookings", ct);
    public Task<Booking> BookAsync(BookingRequest request, CancellationToken ct = default) =>
        Send<Booking>(HttpMethod.Post, $"slots/{request.SlotId}/bookings", WireJson.Write(request), ct,
            request.Version, request.OperationId);
    public Task CancelBookingAsync(Guid bookingId, int version, CancellationToken ct = default) =>
        Post<NoContent>($"bookings/{bookingId}/cancel", new(), ct, version);
    public Task DecideBookingAsync(Guid bookingId, int version, bool approve, CancellationToken ct = default) =>
        Post<NoContent>($"bookings/{bookingId}/decision", new() { ["approve"] = approve }, ct, version);
    public Task MarkAttendanceAsync(Guid bookingId, int version, Attendance attendance, CancellationToken ct = default) =>
        Put<NoContent>($"bookings/{bookingId}/attendance", new() { ["attendance"] = (int)attendance }, ct, version);
    public Task<Slot> SaveSlotAsync(SlotEdit edit, CancellationToken ct = default) =>
        Send<Slot>(edit.Id.HasValue ? HttpMethod.Put : HttpMethod.Post,
            edit.Id.HasValue ? $"slots/{edit.Id}" : $"gyms/{edit.GymId}/slots", WireJson.Write(edit), ct,
            edit.Id.HasValue ? edit.Version : null);

    public Task<CatalogItem[]> SearchExercisesAsync(CatalogQuery query, CancellationToken ct = default) =>
        Get<CatalogItem[]>($"gyms/{query.GymId}/exercises" + Query(("search", query.Search), ("muscle", query.Muscle),
            ("scope", (int)query.Scope), ("availability", (int?)query.Availability), ("offset", query.Offset), ("limit", query.Limit),
            ("cardio", query.Cardio), ("equipmentId", query.EquipmentId), ("ownOnly", query.OwnOnly), ("descending", query.Descending),
            ("targetGroup", query.TargetGroup), ("focus", query.Focus)), ct);
    public Task<CatalogFilterData> GetCatalogFiltersAsync(Guid gymId, string search, bool favoritesOnly, CancellationToken ct = default) =>
        Get<CatalogFilterData>($"gyms/{gymId}/exercise-filters" + Query(("search", search), ("favoritesOnly", favoritesOnly)), ct);
    public Task<ExerciseDetail> GetExerciseAsync(Guid gymId, Guid exerciseId, CancellationToken ct = default) =>
        Get<ExerciseDetail>($"exercises/{exerciseId}" + Query(("gymId", gymId)), ct);
    public Task<Equipment[]> GetEquipmentAsync(Guid gymId, CancellationToken ct = default) =>
        Get<Equipment[]>($"gyms/{gymId}/equipment", ct);
    public Task<ExecutionOption[]> GetAlternativesAsync(Guid gymId, Guid exerciseId, Guid optionId, CancellationToken ct = default) =>
        Get<ExecutionOption[]>($"gyms/{gymId}/execution-options/alternatives" + Query(("exerciseId", exerciseId), ("optionId", optionId)), ct);
    public Task SetExerciseFavoriteAsync(Guid gymId, Guid exerciseId, bool favorite, CancellationToken ct = default) =>
        Put<NoContent>($"me/favorites/exercise/{exerciseId}", new() { ["favorite"] = favorite, ["gymId"] = gymId.ToString("D") }, ct);
    public Task<Exercise> CreatePersonalExerciseAsync(Guid gymId, string name, string instructions,
        string muscle, MeasurementScheme scheme, CancellationToken ct = default) =>
        Post<Exercise>("me/exercises", new() { ["gymId"] = gymId.ToString("D"), ["name"] = name, ["instructions"] = instructions,
            ["muscle"] = muscle, ["scheme"] = (int)scheme }, ct);
    public Task<Equipment> SaveEquipmentAsync(EquipmentEdit edit, CancellationToken ct = default) =>
        Send<Equipment>(edit.Id.HasValue ? HttpMethod.Put : HttpMethod.Post, edit.Id.HasValue
            ? $"gyms/{edit.GymId}/equipment/{edit.Id}" : $"gyms/{edit.GymId}/equipment", WireJson.Write(edit), ct,
            edit.Id.HasValue ? edit.Version : null);
    public Task<ExecutionOption> SaveCompatibilityAsync(Guid gymId, Guid exerciseId, Guid[] equipmentIds,
        bool verified, CancellationToken ct = default) =>
        Post<ExecutionOption>($"gyms/{gymId}/execution-options", new() { ["exerciseId"] = exerciseId.ToString("D"),
            ["equipmentIds"] = new JsonArray(equipmentIds.Select(id => (JsonNode?)JsonValue.Create(id.ToString("D"))).ToArray()),
            ["verified"] = verified }, ct);
    public Task SetGymSelectionAsync(Guid gymId, Guid exerciseId, bool selected, CancellationToken ct = default) =>
        Put<NoContent>($"gyms/{gymId}/exercise-selection/{exerciseId}", new() { ["selected"] = selected }, ct);

    public Task<PlanList> GetPlansAsync(Guid ownerId, CancellationToken ct = default) =>
        Get<PlanList>($"users/{ownerId}/plans", ct);
    public Task<PlanOverview> GetPlanOverviewAsync(Guid ownerId, Guid gymId, CancellationToken ct = default) =>
        Get<PlanOverview>($"users/{ownerId}/plan-overview" + Query(("gymId", gymId)), ct);
    public Task<Plan> SavePlanAsync(PlanEdit edit, CancellationToken ct = default) =>
        Send<Plan>(HttpMethod.Post, edit.Id.HasValue ? $"plans/{edit.Id}/versions" : $"users/{edit.OwnerId}/plans",
            WireJson.Write(edit), ct, edit.Id.HasValue ? edit.Version : null);
    public Task ArchivePlanAsync(Guid planId, int version, CancellationToken ct = default) =>
        Post<NoContent>($"plans/{planId}/archive", new(), ct, version);
    public Task<AssignedPlan> AssignPlanAsync(Guid planId, Guid versionId, Guid clientId, CancellationToken ct = default) =>
        Post<AssignedPlan>($"plans/{planId}/assignments", new() { ["versionId"] = versionId.ToString("D"), ["clientId"] = clientId.ToString("D") }, ct);
    public Task<Plan> CopyAssignedPlanAsync(Guid assignmentId, CancellationToken ct = default) =>
        Post<Plan>($"plan-assignments/{assignmentId}/personal-copies", new(), ct);
    public Task<Plan> CreateFromWorkoutAsync(Guid workoutId, CancellationToken ct = default) =>
        Post<Plan>($"workouts/{workoutId}/plan", new(), ct);
    public Task<ProfileProgress> GetProfileProgressAsync(CancellationToken ct = default) =>
        Get<ProfileProgress>("me/progress", ct);
    public Task<Workout[]> GetHistoryAsync(HistoryQuery query, CancellationToken ct = default) =>
        Get<Workout[]>($"users/{query.OwnerId}/workouts" + Query(("gymId", query.GymId), ("exerciseId", query.ExerciseId),
            ("optionId", query.OptionId), ("from", query.From), ("to", query.To), ("offset", query.Offset), ("limit", query.Limit)), ct);
    public Task<WorkoutDetail> GetWorkoutAsync(Guid workoutId, CancellationToken ct = default) =>
        Get<WorkoutDetail>($"workouts/{workoutId}", ct);
    public Task<WorkoutDetail> ReviseAsync(WorkoutRevision revision, CancellationToken ct = default) =>
        Send<WorkoutDetail>(HttpMethod.Patch, $"workouts/{revision.WorkoutId}", WireJson.Write(revision), ct, revision.Version);
    public Task AuthorizeWorkoutAsync(Guid ownerId, Guid gymId, CancellationToken ct = default) =>
        Get<NoContent>($"users/{ownerId}/workout-access" + Query(("gymId", gymId)), ct);
    // Older local servers return 200 with an empty body when the machine has no note yet.
    public Task<string?> GetExerciseNoteAsync(Guid ownerId, Guid exerciseId, Guid optionId, CancellationToken ct = default) =>
        api.SendAsync<string?>(HttpMethod.Get, $"users/{ownerId}/exercise-notes/{exerciseId}/{optionId}",
            null, true, null, null, ct, allowEmptyBody: true);
    public Task SaveExerciseNoteAsync(Guid ownerId, Guid exerciseId, Guid optionId, string note, CancellationToken ct = default) =>
        Put<NoContent>($"users/{ownerId}/exercise-notes/{exerciseId}/{optionId}", new() { ["note"] = note }, ct);

    public Task<Person?> FindClientAsync(Guid gymId, string email, CancellationToken ct = default) =>
        Post<Person?>("coaching/client-lookup", new() { ["gymId"] = gymId.ToString("D"), ["email"] = email }, ct);
    public Task<CoachLink> AssignClientAsync(Guid gymId, Guid clientId, CancellationToken ct = default) =>
        Post<CoachLink>("coaching/assignments", new() { ["gymId"] = gymId.ToString("D"), ["clientId"] = clientId.ToString("D") }, ct);
    public Task<CoachLink[]> GetCoachingAsync(CancellationToken ct = default) => Get<CoachLink[]>("coaching/clients", ct);
    public Task EndAssignmentAsync(Guid assignmentId, CancellationToken ct = default) =>
        Post<NoContent>($"coaching/assignments/{assignmentId}/end", new(), ct);
    public Task<AccessRequest[]> GetAccessRequestsAsync(Guid gymId, CancellationToken ct = default) =>
        Get<AccessRequest[]>($"gyms/{gymId}/access-requests", ct);
    public Task DecideAccessAsync(Guid gymId, Guid userId, AccessStatus status, CancellationToken ct = default) =>
        Post<NoContent>($"gyms/{gymId}/access-decisions", new() { ["userId"] = userId.ToString("D"), ["status"] = (int)status }, ct);
    public Task<Grant[]> GetGrantsAsync(Guid gymId, CancellationToken ct = default) =>
        Get<Grant[]>($"gyms/{gymId}/permission-grants", ct);
    public Task SetGrantAsync(Guid gymId, Guid userId, Permission permissions, CancellationToken ct = default) =>
        Put<NoContent>($"gyms/{gymId}/permission-grants/{userId}", new() { ["permissions"] = (int)permissions }, ct);
    public Task<GymTheme> SaveThemeAsync(GymTheme theme, CancellationToken ct = default) =>
        Send<GymTheme>(HttpMethod.Put, $"gyms/{theme.GymId}/theme", WireJson.Write(theme), ct, theme.Version);
    public Task<InboxMessage[]> GetInboxAsync(CancellationToken ct = default) =>
        Get<InboxMessage[]>("me/notifications", ct);
    public Task MarkReadAsync(Guid messageId, CancellationToken ct = default) =>
        Post<NoContent>($"me/notifications/{messageId}/read", new(), ct);
    public Task<NotificationPreferences> GetNotificationPreferencesAsync(CancellationToken ct = default) =>
        Get<NotificationPreferences>("me/notification-preferences", ct);
    public Task SaveNotificationPreferencesAsync(NotificationPreferences preferences, CancellationToken ct = default) =>
        Send<NoContent>(HttpMethod.Put, "me/notification-preferences", WireJson.Write(preferences), ct);
}
