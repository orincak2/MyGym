using System.Text.Json.Serialization;

namespace MyGym.Core;

public enum DataMode { DemoLocal, Rest, LocalApi }
public enum ErrorCode
{
    Validation, Unauthorized, Forbidden, Revoked, NotFound, Conflict, CapacityChanged,
    StorageFailure, Unavailable, NotConfigured, OperationPending, RateLimited
}

public sealed class GymException(
    ErrorCode code, string messageKey, Exception? inner = null, TimeSpan? retryAfter = null)
    : Exception(messageKey, inner)
{
    public ErrorCode Code { get; } = code;
    public string MessageKey { get; } = messageKey;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

public enum Provider { Email, Google, Facebook, Apple }
public enum AccessStatus { None, Pending, Approved, Rejected, Revoked }

[Flags]
public enum Permission
{
    None = 0, Coach = 1, AccessApprove = 2, MembershipPair = 4, VisitCorrect = 8,
    ScheduleManage = 16, AttendanceManage = 32, CatalogManage = 64, ThemeManage = 128,
    Admin = 256, MembershipManage = 512, EntryConfirm = 1024
}

public sealed record Person(Guid Id, string Name, string Email);
public sealed record Session(Person Person, Provider Provider, bool Verified, Guid? GymId);
public sealed record Credentials(string Email, string Password, string? Name = null);
public sealed record AccountAction(string Message, string? DemoCode);
public sealed record SessionTokens(string AccessToken, string RefreshToken);
public sealed record AuthResponse(Session Session, SessionTokens Tokens);
public sealed record Gym(Guid Id, string Name, string TimeZoneId, string Address, string IconKey,
    AccessStatus Access, Permission Permissions, bool Favorite, bool RequiresApproval)
{
    public GymOpeningInterval[]? WeeklyOpeningHours { get; init; }
    public GymAnnouncement? Announcement { get; init; }
    public GymCoordinates? Coordinates { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GymPickerColors? PickerColors { get; init; }
}
public sealed record GymCoordinates(double Latitude, double Longitude);
// ISO weekday (Monday = 1). Local minutes since midnight, with 1440 denoting the end of the day.
public sealed record GymOpeningInterval(int DayOfWeek, int StartMinute, int EndMinute);
public sealed record GymAnnouncement(string Title, string? Message = null, string? ImageUrl = null, bool ImageOnly = false);
public sealed record Palette(string Background, string Surface, string Text, string Muted,
    string Accent, string OnAccent, string Error, string Border);
public sealed record GymPickerColors(Palette Light, Palette Dark);
public sealed record CardOutlineSettings(bool? Enabled = null, string? LightColor = null, string? DarkColor = null);
public sealed record ButtonColors(string? Background = null, string? Text = null);
public sealed record ButtonAppearanceSettings(ButtonColors? Light = null, ButtonColors? Dark = null);
public sealed record GymTheme(Guid GymId, int Version, Palette Light, Palette Dark,
    string FontKey, double Radius, string Logo)
{
    public double? CardRadius { get; init; }
    public int? ButtonRadius { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardOutlineSettings? CardOutline { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ButtonAppearanceSettings? Buttons { get; init; }
}
public sealed record AccessRequest(Person Person, AccessStatus Status);
public sealed record Grant(Person Person, Permission Permissions);
public sealed record SwitchRequest(Guid OperationId, Guid GymId, FinishIntent? Finish);
public sealed record SwitchReceipt(Guid OperationId, Guid GymId, Guid? WorkoutId);
public sealed record CoachLink(Guid Id, Person Trainer, Person Client, Guid GymId,
    DateTimeOffset StartedAt, DateTimeOffset? EndedAt);
public sealed record InboxMessage(Guid Id, string Kind, string Title, string Body, Guid? GymId,
    Guid? TargetId, DateTimeOffset CreatedAt, bool Read);
public sealed record NotificationPreferences(bool Push, bool Email);
