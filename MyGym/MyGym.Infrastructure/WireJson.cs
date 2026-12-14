using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using MyGym.Core;
using MyGym.Infrastructure.Content;
using MyGym.Infrastructure.Rest;

namespace MyGym.Infrastructure;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    Converters = [typeof(UtcTimeConverter)])]
[JsonSerializable(typeof(Session))]
[JsonSerializable(typeof(AuthResponse))]
[JsonSerializable(typeof(SessionTokens))]
[JsonSerializable(typeof(AccountAction))]
[JsonSerializable(typeof(Credentials))]
[JsonSerializable(typeof(SocialSignInRequest))]
[JsonSerializable(typeof(SocialSignInStart))]
[JsonSerializable(typeof(SocialSignInCompletion))]
[JsonSerializable(typeof(SocialProviderStatus[]))]
[JsonSerializable(typeof(Gym[]))]
[JsonSerializable(typeof(Gym))]
[JsonSerializable(typeof(GymOpeningInterval[]))]
[JsonSerializable(typeof(GymTheme))]
[JsonSerializable(typeof(SwitchRequest))]
[JsonSerializable(typeof(SwitchReceipt))]
[JsonSerializable(typeof(Person))]
[JsonSerializable(typeof(CoachLink))]
[JsonSerializable(typeof(CoachLink[]))]
[JsonSerializable(typeof(InboxMessage[]))]
[JsonSerializable(typeof(NotificationPreferences))]
[JsonSerializable(typeof(AccessRequest[]))]
[JsonSerializable(typeof(Grant[]))]
[JsonSerializable(typeof(Exercise))]
[JsonSerializable(typeof(Exercise[]))]
[JsonSerializable(typeof(ExerciseDetail))]
[JsonSerializable(typeof(Equipment))]
[JsonSerializable(typeof(Equipment[]))]
[JsonSerializable(typeof(EquipmentEdit))]
[JsonSerializable(typeof(ExecutionOption))]
[JsonSerializable(typeof(ExecutionOption[]))]
[JsonSerializable(typeof(CatalogItem[]))]
[JsonSerializable(typeof(CatalogFilterData))]
[JsonSerializable(typeof(CatalogQuery))]
[JsonSerializable(typeof(PlanDocument))]
[JsonSerializable(typeof(Plan))]
[JsonSerializable(typeof(PlanList))]
[JsonSerializable(typeof(PlanOverview))]
[JsonSerializable(typeof(AssignedPlan))]
[JsonSerializable(typeof(PlanEdit))]
[JsonSerializable(typeof(WorkoutDraft))]
[JsonSerializable(typeof(Workout))]
[JsonSerializable(typeof(Workout[]))]
[JsonSerializable(typeof(WorkoutDetail))]
[JsonSerializable(typeof(ProfileProgress))]
[JsonSerializable(typeof(WorkoutRevision))]
[JsonSerializable(typeof(HistoryQuery))]
[JsonSerializable(typeof(Visit))]
[JsonSerializable(typeof(Visit[]))]
[JsonSerializable(typeof(VisitCorrection))]
[JsonSerializable(typeof(EntryPass))]
[JsonSerializable(typeof(Entitlement[]))]
[JsonSerializable(typeof(Entitlement))]
[JsonSerializable(typeof(MembershipProduct))]
[JsonSerializable(typeof(MembershipProduct[]))]
[JsonSerializable(typeof(MembershipIssue))]
[JsonSerializable(typeof(GymEntryArea[]))]
[JsonSerializable(typeof(EntryPartnerOffer[]))]
[JsonSerializable(typeof(EntryPartnerSettings))]
[JsonSerializable(typeof(PartnerEntryConfirmation))]
[JsonSerializable(typeof(PartnerDemoEntry))]
[JsonSerializable(typeof(VisitExitPass))]
[JsonSerializable(typeof(MemberRecord[]))]
[JsonSerializable(typeof(Slot))]
[JsonSerializable(typeof(Slot[]))]
[JsonSerializable(typeof(SlotEdit))]
[JsonSerializable(typeof(Booking))]
[JsonSerializable(typeof(Booking[]))]
[JsonSerializable(typeof(BookingRequest))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Dictionary<string, string?>))]
[JsonSerializable(typeof(ContentManifest))]
[JsonSerializable(typeof(ContentOption[]))]
[JsonSerializable(typeof(MediaReference[]))]
[JsonSerializable(typeof(RefreshRequest))]
[JsonSerializable(typeof(ApiError))]
internal partial class WireTypes : JsonSerializerContext;

internal sealed class UtcTimeConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTimeOffset().ToUniversalTime();

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
}

internal static class WireJson
{
    internal static JsonTypeInfo<T> Type<T>() =>
        (JsonTypeInfo<T>)(WireTypes.Default.GetTypeInfo(typeof(T)) ??
        throw new InvalidOperationException($"{typeof(T).Name} has no serialization contract."));

    internal static string Write<T>(T value) => JsonSerializer.Serialize(value, Type<T>());
    internal static T Read<T>(string json) => JsonSerializer.Deserialize(json, Type<T>())!;
}
