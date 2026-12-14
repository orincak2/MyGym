namespace MyGym.Core;

public enum EntitlementKind { Time, Count, Partner }
public sealed record Entitlement(Guid Id, Guid GymId, Guid UserId, string Name, EntitlementKind Kind,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, int? Remaining, bool Enabled)
{
    public Guid? ProductId { get; init; }
    public EntryArea Areas { get; init; } = EntryArea.Fitness;
    public int? PriceCents { get; init; }

    public MembershipStatus StatusAt(DateTimeOffset now)
    {
        if (!Enabled) return MembershipStatus.Disabled;
        if (now < ValidFrom) return MembershipStatus.Scheduled;
        if (now >= ValidUntil) return MembershipStatus.Expired;
        if (Kind == EntitlementKind.Partner) return MembershipStatus.PartnerVerificationRequired;
        return Kind == EntitlementKind.Count && Remaining is null or <= 0
            ? MembershipStatus.Exhausted : MembershipStatus.Active;
    }

    public bool IsUsable(DateTimeOffset now) => StatusAt(now) == MembershipStatus.Active;
}

public sealed record MemberRecord(Guid Id, string MemberNumber, string Name, Guid? LinkedUserId);
public sealed record EntryPass(Guid Id, Guid GymId, Guid EntitlementId, DateTimeOffset ExpiresAt, string Payload);
public enum ExitSource { Open, Manual, System, DayBoundaryUnknownExit, Correction }
public sealed record Visit(Guid Id, Guid GymId, Guid UserId, string GymName, string TimeZoneId,
    DateTimeOffset EnteredAt, DateTimeOffset? ExitedAt, DateTimeOffset? ClosedAt, ExitSource Source, int Version)
{
    public EntryArea? Area { get; init; }
    public Guid? EntitlementId { get; init; }
    public EntryPartner? Partner { get; init; }
}
public sealed record VisitCorrection(Guid VisitId, DateTimeOffset? ExitedAt, string Reason, int Version);

public enum SlotKind { Group, Service }
public enum BookingStatus { PendingApproval, Confirmed, Rejected, Cancelled, Expired }
public enum Attendance { Unknown, Attended, NoShow }
public enum RequestKind { Normal, OverCapacity }

[Flags]
public enum ApprovalReason { None = 0, Capacity = 1, PenaltyThreshold = 2 }

public sealed record Slot(Guid Id, Guid GymId, string Name, SlotKind Kind, DateTimeOffset Start,
    DateTimeOffset End, DateTimeOffset Deadline, Guid? TrainerId, string? TrainerName,
    int Capacity, int Held, int PenaltyThreshold, int Version, bool Cancelled);
public sealed record SlotEdit(Guid? Id, Guid GymId, string Name, SlotKind Kind, DateTimeOffset Start,
    DateTimeOffset End, DateTimeOffset Deadline, Guid? TrainerId, int Capacity, int PenaltyThreshold,
    int Version, bool Cancelled);
public sealed record Booking(Guid Id, Slot Slot, Person Person, BookingStatus Status, RequestKind Kind,
    ApprovalReason Reasons, Attendance Attendance, int Version, bool HoldsSeat);
public sealed record BookingRequest(Guid OperationId, Guid SlotId, int Version, RequestKind Kind);
