namespace MyGym.Core;

public interface IIdentityService
{
    Task<Session?> GetSessionAsync(CancellationToken ct = default);
    Task<AccountAction> RegisterAsync(Credentials credentials, CancellationToken ct = default);
    Task<Session> SignInAsync(Credentials credentials, CancellationToken ct = default);
    Task<Session> ProviderSignInAsync(Provider provider, string? credential, CancellationToken ct = default);
    Task<AccountAction> RequestVerificationAsync(CancellationToken ct = default);
    Task<AccountAction> ChangeVerificationEmailAsync(string email, CancellationToken ct = default);
    Task VerifyEmailAsync(string code, CancellationToken ct = default);
    Task<AccountAction> RequestPasswordResetAsync(string email, CancellationToken ct = default);
    Task ResetPasswordAsync(string code, string password, CancellationToken ct = default);
    Task SignOutAsync(CancellationToken ct = default);
}

public interface ISocialSignInService
{
    Task<SocialSignInStart> StartSocialAsync(SocialSignInRequest request, bool link, CancellationToken ct = default);
    Task CompleteSocialAsync(SocialSignInCompletion request, bool link, CancellationToken ct = default);
    Task<SocialProviderStatus[]> GetSocialProvidersAsync(CancellationToken ct = default);
}

public interface IGymContextService
{
    Task<Gym[]> SearchGymsAsync(string search, CancellationToken ct = default);
    Task<Gym> RequestAccessAsync(Guid gymId, CancellationToken ct = default);
    Task SetGymFavoriteAsync(Guid gymId, bool favorite, CancellationToken ct = default);
    Task<SwitchReceipt> SwitchAsync(SwitchRequest request, CancellationToken ct = default);
    Task<SwitchReceipt?> FindOperationAsync(Guid operationId, CancellationToken ct = default);
    Task<GymTheme> GetThemeAsync(Guid gymId, CancellationToken ct = default);
}

public interface IMembershipService
{
    Task<Entitlement[]> GetMembershipsAsync(Guid gymId, CancellationToken ct = default);
    Task<MembershipProduct[]> GetMembershipProductsAsync(Guid gymId, CancellationToken ct = default);
    Task<MembershipProduct> SaveMembershipProductAsync(Guid gymId, MembershipProduct product, CancellationToken ct = default);
    Task<Entitlement> IssueMembershipAsync(Guid gymId, MembershipIssue request, CancellationToken ct = default);
    Task<GymEntryArea[]> GetEntryAreasAsync(Guid gymId, CancellationToken ct = default);
    Task SaveEntryAreasAsync(Guid gymId, GymEntryArea[] areas, CancellationToken ct = default);
    Task<EntryPartnerOffer[]> GetEntryPartnersAsync(Guid gymId, CancellationToken ct = default);
    Task<EntryPartnerSettings?> GetEntryPartnerSettingsAsync(Guid gymId, EntryPartner partner, CancellationToken ct = default);
    Task SaveEntryPartnerAsync(Guid gymId, EntryPartner partner, EntryPartnerSettings settings, CancellationToken ct = default);
    Task<MemberRecord[]> FindMembersAsync(Guid gymId, string search, CancellationToken ct = default);
    Task PairMembershipAsync(Guid gymId, Guid memberId, string email, CancellationToken ct = default);
}

public interface IVisitService
{
    Task<EntryPass> IssueEntryPassAsync(Guid gymId, Guid entitlementId, CancellationToken ct = default);
    Task<Visit> ConfirmPartnerEntryAsync(Guid gymId, PartnerEntryConfirmation request, CancellationToken ct = default);
    Task<VisitExitPass> IssueExitPassAsync(Guid visitId, CancellationToken ct = default);
    Task<Visit[]> GetVisitsAsync(Guid gymId, CancellationToken ct = default);
    Task EndVisitAsync(Guid visitId, CancellationToken ct = default);
    Task<Visit[]> GetGymVisitsAsync(Guid gymId, CancellationToken ct = default);
    Task CorrectVisitAsync(VisitCorrection correction, CancellationToken ct = default);
}

public interface IBookingService
{
    Task<Slot[]> GetSlotsAsync(Guid gymId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
    Task<Slot> GetSlotAsync(Guid slotId, CancellationToken ct = default);
    Task<Booking[]> GetBookingsAsync(CancellationToken ct = default);
    Task<Booking[]> GetSlotBookingsAsync(Guid slotId, CancellationToken ct = default);
    Task<Booking> BookAsync(BookingRequest request, CancellationToken ct = default);
    Task CancelBookingAsync(Guid bookingId, int version, CancellationToken ct = default);
    Task DecideBookingAsync(Guid bookingId, int version, bool approve, CancellationToken ct = default);
    Task MarkAttendanceAsync(Guid bookingId, int version, Attendance attendance, CancellationToken ct = default);
    Task<Slot> SaveSlotAsync(SlotEdit edit, CancellationToken ct = default);
}

public interface ICatalogService
{
    Task<CatalogItem[]> SearchExercisesAsync(CatalogQuery query, CancellationToken ct = default);
    Task<CatalogFilterData> GetCatalogFiltersAsync(Guid gymId, string search, bool favoritesOnly, CancellationToken ct = default);
    Task<ExerciseDetail> GetExerciseAsync(Guid gymId, Guid exerciseId, CancellationToken ct = default);
    Task<Equipment[]> GetEquipmentAsync(Guid gymId, CancellationToken ct = default);
    Task<ExecutionOption[]> GetAlternativesAsync(Guid gymId, Guid exerciseId, Guid optionId, CancellationToken ct = default);
    Task SetExerciseFavoriteAsync(Guid gymId, Guid exerciseId, bool favorite, CancellationToken ct = default);
    Task<Exercise> CreatePersonalExerciseAsync(Guid gymId, string name, string instructions,
        string muscle, MeasurementScheme scheme, CancellationToken ct = default);
}

public interface ICatalogAdminService
{
    Task<Equipment> SaveEquipmentAsync(EquipmentEdit edit, CancellationToken ct = default);
    Task<ExecutionOption> SaveCompatibilityAsync(Guid gymId, Guid exerciseId, Guid[] equipmentIds,
        bool verified, CancellationToken ct = default);
    Task SetGymSelectionAsync(Guid gymId, Guid exerciseId, bool selected, CancellationToken ct = default);
}

public interface IPlanService
{
    Task<PlanList> GetPlansAsync(Guid ownerId, CancellationToken ct = default);
    Task<PlanOverview> GetPlanOverviewAsync(Guid ownerId, Guid gymId, CancellationToken ct = default);
    Task<Plan> SavePlanAsync(PlanEdit edit, CancellationToken ct = default);
    Task ArchivePlanAsync(Guid planId, int version, CancellationToken ct = default);
    Task<AssignedPlan> AssignPlanAsync(Guid planId, Guid versionId, Guid clientId, CancellationToken ct = default);
    Task<Plan> CopyAssignedPlanAsync(Guid assignmentId, CancellationToken ct = default);
    Task<Plan> CreateFromWorkoutAsync(Guid workoutId, CancellationToken ct = default);
}

public interface IWorkoutService
{
    Task<ProfileProgress> GetProfileProgressAsync(CancellationToken ct = default);
    Task<Workout[]> GetHistoryAsync(HistoryQuery query, CancellationToken ct = default);
    Task<WorkoutDetail> GetWorkoutAsync(Guid workoutId, CancellationToken ct = default);
    Task<WorkoutDetail> ReviseAsync(WorkoutRevision revision, CancellationToken ct = default);
    Task AuthorizeWorkoutAsync(Guid ownerId, Guid gymId, CancellationToken ct = default);
    Task<string?> GetExerciseNoteAsync(Guid ownerId, Guid exerciseId, Guid optionId, CancellationToken ct = default);
    Task SaveExerciseNoteAsync(Guid ownerId, Guid exerciseId, Guid optionId, string note, CancellationToken ct = default);
}

public interface IWorkoutDraftStore
{
    Task<WorkoutDraft?> GetAsync(Guid ownerId, CancellationToken ct = default);
    Task SaveAsync(WorkoutDraft draft, int? expectedRevision, CancellationToken ct = default);
    Task RemoveAsync(Guid draftId, int expectedRevision, CancellationToken ct = default);
}

public interface ICoachingService
{
    Task<Person?> FindClientAsync(Guid gymId, string email, CancellationToken ct = default);
    Task<CoachLink> AssignClientAsync(Guid gymId, Guid clientId, CancellationToken ct = default);
    Task<CoachLink[]> GetCoachingAsync(CancellationToken ct = default);
    Task EndAssignmentAsync(Guid assignmentId, CancellationToken ct = default);
}

public interface IDelegatedGymService
{
    Task<AccessRequest[]> GetAccessRequestsAsync(Guid gymId, CancellationToken ct = default);
    Task DecideAccessAsync(Guid gymId, Guid userId, AccessStatus status, CancellationToken ct = default);
    Task<Grant[]> GetGrantsAsync(Guid gymId, CancellationToken ct = default);
    Task SetGrantAsync(Guid gymId, Guid userId, Permission permissions, CancellationToken ct = default);
    Task<GymTheme> SaveThemeAsync(GymTheme theme, CancellationToken ct = default);
}

public interface INotificationService
{
    Task<InboxMessage[]> GetInboxAsync(CancellationToken ct = default);
    Task MarkReadAsync(Guid messageId, CancellationToken ct = default);
    Task<NotificationPreferences> GetNotificationPreferencesAsync(CancellationToken ct = default);
    Task SaveNotificationPreferencesAsync(NotificationPreferences preferences, CancellationToken ct = default);
}

public interface ITokenStore
{
    Task<SessionTokens?> ReadAsync(CancellationToken ct);
    Task WriteAsync(SessionTokens tokens, CancellationToken ct);
    Task ClearAsync(CancellationToken ct);
}

public interface IDataStartup
{
    Task InitializeAsync(CancellationToken ct = default);
}

public enum DemoFault { None, StorageFailure, TimeoutAfterCommit, Offline, DeliveryFailure }
public interface IEntrySimulation
{
    Task<Visit> ConfirmEntryAsync(Guid passId, Guid eventId, CancellationToken ct = default);
    Task<Visit> SimulatePartnerEntryAsync(Guid gymId, PartnerDemoEntry request, CancellationToken ct = default);
}

public interface IDemoTools : IEntrySimulation
{
    Task<Visit> ConfirmExitAsync(Guid visitId, Guid eventId, DateTimeOffset exit, CancellationToken ct = default);
    Task ResetAsync(CancellationToken ct = default);
    void Advance(TimeSpan time);
    void FailNext(DemoFault fault);
}
