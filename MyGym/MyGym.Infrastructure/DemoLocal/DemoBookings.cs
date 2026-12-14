using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    private const string SlotQuery = """
        SELECT s.id,s.gym,s.name,s.kind,s.start,s.end,s.deadline,s.trainer,u.name,s.capacity,
            (SELECT count(*) FROM bookings b WHERE b.slot=s.id AND b.holds=1),
            s.threshold,s.version,s.cancelled FROM slots s LEFT JOIN users u ON u.id=s.trainer
        """;
    private static Slot SlotAt(SqliteDataReader r) => new(r.Id(0), r.Id(1), r.Text(2), (SlotKind)r.Int(3),
        r.Time(4), r.Time(5), r.Time(6), r.MaybeId(7), r.MaybeText(8), r.Int(9), r.Int(10), r.Int(11), r.Int(12), r.Bool(13));

    private static Slot SlotIn(SqliteConnection db, SqliteTransaction tx, Guid id) =>
        db.Rows(tx, SlotQuery + " WHERE s.id=$id", SlotAt, ("$id", id)).SingleOrDefault() ??
        throw new GymException(ErrorCode.NotFound, "SlotNotFound");

    private const string BookingQuery = """
        SELECT b.id,b.slot,u.id,u.name,u.email,b.status,b.kind,b.reasons,b.attendance,b.version,b.holds
        FROM bookings b JOIN users u ON u.id=b.user_id
        """;

    private static Booking BookingAt(SqliteConnection db, SqliteTransaction tx, SqliteDataReader r) =>
        new(r.Id(0), SlotIn(db, tx, r.Id(1)), PersonAt(r, 2), (BookingStatus)r.Int(5), (RequestKind)r.Int(6),
            (ApprovalReason)r.Int(7), (Attendance)r.Int(8), r.Int(9), r.Bool(10));

    private static Booking BookingIn(SqliteConnection db, SqliteTransaction tx, Guid id) =>
        db.Rows(tx, BookingQuery + " WHERE b.id=$id", r => BookingAt(db, tx, r), ("$id", id)).SingleOrDefault() ??
        throw new GymException(ErrorCode.NotFound, "BookingNotFound");

    private void ExpireRequests(SqliteConnection db, SqliteTransaction tx) =>
        db.Run(tx, """
            UPDATE bookings SET status=4,holds=0,version=version+1
            WHERE status=0 AND EXISTS(SELECT 1 FROM slots WHERE slots.id=bookings.slot AND start<=$now)
            """, ("$now", Now));

    public Task<Slot[]> GetSlotsAsync(Guid gymId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequireAccess(db, tx, gymId, Actor(db, tx).Person.Id);
            ExpireRequests(db, tx);
            return db.Rows(tx, SlotQuery + " WHERE s.gym=$gym AND s.start>=$from AND s.start<$to ORDER BY s.start,s.id",
                SlotAt, ("$gym", gymId), ("$from", from), ("$to", to));
        }, ct);

    public Task<Slot> GetSlotAsync(Guid slotId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            ExpireRequests(db, tx);
            var slot = SlotIn(db, tx, slotId);
            RequireAccess(db, tx, slot.GymId, Actor(db, tx).Person.Id);
            return slot;
        }, ct);

    public Task<Booking[]> GetBookingsAsync(CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var user = Actor(db, tx).Person.Id;
            ExpireRequests(db, tx);
            return db.Rows(tx, BookingQuery + " " + """
                WHERE b.user_id=$user AND EXISTS(SELECT 1 FROM slots s JOIN gym_access a ON a.gym=s.gym
                    WHERE s.id=b.slot AND a.user_id=$user AND a.status=2)
                """, r => BookingAt(db, tx, r), ("$user", user)).OrderByDescending(b => b.Slot.Start).ToArray();
        }, ct);

    public Task<Booking[]> GetSlotBookingsAsync(Guid slotId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            ExpireRequests(db, tx);
            var slot = SlotIn(db, tx, slotId);
            RequireSlotActor(db, tx, slot, Permission.ScheduleManage | Permission.AttendanceManage);
            return db.Rows(tx, BookingQuery + " WHERE b.slot=$slot ORDER BY u.name",
                r => BookingAt(db, tx, r), ("$slot", slotId));
        }, ct);

    public Task<Booking> BookAsync(BookingRequest request, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            ExpireRequests(db, tx);
            var actor = Actor(db, tx).Person.Id;
            var hash = Hash(WireJson.Write(request));
            var slot = SlotIn(db, tx, request.SlotId);
            RequireAccess(db, tx, slot.GymId, actor);
            if (Receipt<Booking>(db, tx, actor, request.OperationId, "booking", hash) is { } repeat)
                return repeat;
            Rules.CheckVersion(request.Version, slot.Version);
            Rules.Require(Enum.IsDefined(request.Kind), ErrorCode.Validation, "InvalidBooking");
            var now = Now;
            var points = db.Count(tx, """
                SELECT count(*) FROM penalties p JOIN bookings b ON b.id=p.booking JOIN slots s ON s.id=b.slot
                WHERE b.user_id=$actor AND s.gym=$gym AND p.counted>=$from AND p.counted<$now
                """, ("$actor", actor), ("$gym", slot.GymId), ("$from", now.AddDays(-90)), ("$now", now));
            var reasons = Rules.BookingReasons(slot, request.Kind, (int)points, now);
            var status = reasons == ApprovalReason.None ? BookingStatus.Confirmed : BookingStatus.PendingApproval;
            var id = Guid.NewGuid();
            db.Run(tx, """
                INSERT INTO bookings(id,slot,user_id,status,kind,reasons,holds) VALUES($id,$slot,$user,$status,$kind,$reasons,$holds)
                """, ("$id", id), ("$slot", slot.Id), ("$user", actor), ("$status", status), ("$kind", request.Kind),
                ("$reasons", reasons), ("$holds", request.Kind == RequestKind.Normal));
            Notify(db, tx, actor, "booking", slot.Name, status == BookingStatus.Confirmed
                ? "Rezervácia potvrdená." : "Žiadosť čaká na schválenie.", slot.GymId, slot.Id);
            if (status == BookingStatus.PendingApproval && slot.TrainerId is { } trainer)
                Notify(db, tx, trainer, "slot", slot.Name, "Nová žiadosť o rezerváciu.", slot.GymId, slot.Id);
            var result = BookingIn(db, tx, id);
            Record(db, tx, actor, request.OperationId, "booking", hash, result);
            return result;
        }, ct);

    public Task CancelBookingAsync(Guid bookingId, int version, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = Actor(db, tx).Person.Id;
            var booking = BookingIn(db, tx, bookingId);
            RequireAccess(db, tx, booking.Slot.GymId, actor);
            Rules.Require(actor == booking.Person.Id, ErrorCode.Forbidden, "PermissionRequired");
            Rules.CheckVersion(version, booking.Version);
            var now = Now;
            Rules.Require(now < booking.Slot.Start && booking.Status is BookingStatus.PendingApproval or BookingStatus.Confirmed,
                ErrorCode.Conflict, "SlotClosed");
            var rescheduled = db.Count(tx, "SELECT rescheduled FROM bookings WHERE id=$id", ("$id", bookingId)) == 1;
            if (booking.Status == BookingStatus.Confirmed && Rules.LateCancellation(now, booking.Slot.Deadline, rescheduled))
                SetPenalty(db, tx, bookingId, now, "late");
            db.Run(tx, "UPDATE bookings SET status=3,holds=0,version=version+1 WHERE id=$id", ("$id", bookingId));
            return AuditBooking(db, tx, booking, actor, "cancel");
        }, ct);

    public Task DecideBookingAsync(Guid bookingId, int version, bool approve, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var booking = BookingIn(db, tx, bookingId);
            var actor = RequireSlotActor(db, tx, booking.Slot, Permission.ScheduleManage);
            Rules.Require(booking.Kind != RequestKind.OverCapacity || actor == booking.Slot.TrainerId,
                ErrorCode.Forbidden, "AssignedCoachRequired");
            Rules.CheckVersion(version, booking.Version);
            Rules.Require(booking.Status == BookingStatus.PendingApproval && Now < booking.Slot.Start &&
                !booking.Slot.Cancelled, ErrorCode.Conflict, "SlotClosed");
            if (approve && booking.Kind == RequestKind.OverCapacity)
                db.Run(tx, "UPDATE slots SET capacity=max(capacity+1,$needed),version=version+1 WHERE id=$id",
                    ("$needed", booking.Slot.Held + 1), ("$id", booking.Slot.Id));
            db.Run(tx, "UPDATE bookings SET status=$status,holds=$holds,version=version+1 WHERE id=$id",
                ("$id", bookingId), ("$status", approve ? BookingStatus.Confirmed : BookingStatus.Rejected), ("$holds", approve));
            Notify(db, tx, booking.Person.Id, "booking", booking.Slot.Name,
                approve ? "Žiadosť schválená." : "Žiadosť zamietnutá.", booking.Slot.GymId, booking.Slot.Id);
            return AuditBooking(db, tx, booking, actor, approve ? "approve" : "reject");
        }, ct);

    public Task MarkAttendanceAsync(Guid bookingId, int version, Attendance attendance, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var booking = BookingIn(db, tx, bookingId);
            var actor = RequireSlotActor(db, tx, booking.Slot, Permission.AttendanceManage);
            Rules.CheckVersion(version, booking.Version);
            Rules.Require(Now >= booking.Slot.End && booking.Status == BookingStatus.Confirmed &&
                !booking.Slot.Cancelled && Enum.IsDefined(attendance), ErrorCode.Validation, "InvalidAttendance");
            if (attendance == Attendance.NoShow)
                SetPenalty(db, tx, booking.Id, booking.Slot.End, "no-show");
            else
                db.Run(tx, "DELETE FROM penalties WHERE booking=$id AND reason='no-show'", ("$id", booking.Id));
            db.Run(tx, "UPDATE bookings SET attendance=$attendance,version=version+1 WHERE id=$id",
                ("$id", booking.Id), ("$attendance", attendance));
            return AuditBooking(db, tx, booking, actor, "attendance");
        }, ct);

    public Task<Slot> SaveSlotAsync(SlotEdit edit, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var original = edit.Id.HasValue ? SlotIn(db, tx, edit.Id.Value) : null;
            Guid actor;
            if (original is not null)
            {
                Rules.Require(original.GymId == edit.GymId, ErrorCode.Forbidden, "PermissionRequired");
                actor = RequireSlotActor(db, tx, original, Permission.ScheduleManage);
                Rules.CheckVersion(edit.Version, original.Version);
                Rules.Require(original.Start > Now && !original.Cancelled, ErrorCode.Conflict, "SlotClosed");
            }
            else
                actor = RequirePermission(db, tx, edit.GymId, Permission.ScheduleManage);
            Rules.Require(!string.IsNullOrWhiteSpace(edit.Name) && Enum.IsDefined(edit.Kind) &&
                edit.Start > Now && edit.End > edit.Start && edit.Deadline <= edit.Start && edit.Capacity > 0 &&
                edit.PenaltyThreshold > 0, ErrorCode.Validation, "InvalidSlot");
            if (edit.TrainerId is { } trainer)
            {
                RequireAccess(db, tx, edit.GymId, trainer);
                Rules.Require((Permissions(db, tx, edit.GymId, trainer) & Permission.Coach) != 0,
                    ErrorCode.Validation, "InvalidCoach");
            }
            var gymPermissions = Permissions(db, tx, edit.GymId, actor);
            Rules.Require(Rules.CanManage(gymPermissions, Permission.ScheduleManage) || edit.TrainerId == actor,
                ErrorCode.Forbidden, "PermissionRequired");
            var id = edit.Id ?? Guid.NewGuid();
            db.Run(tx, """
                INSERT INTO slots VALUES($id,$gym,$name,$kind,$start,$end,$deadline,$trainer,$capacity,$threshold,1,$cancelled)
                ON CONFLICT(id) DO UPDATE SET name=excluded.name,kind=excluded.kind,start=excluded.start,end=excluded.end,
                deadline=excluded.deadline,trainer=excluded.trainer,capacity=excluded.capacity,threshold=excluded.threshold,
                cancelled=excluded.cancelled,version=slots.version+1
                """, ("$id", id), ("$gym", edit.GymId), ("$name", edit.Name.Trim()), ("$kind", edit.Kind),
                ("$start", edit.Start), ("$end", edit.End), ("$deadline", edit.Deadline), ("$trainer", edit.TrainerId),
                ("$capacity", edit.Capacity), ("$threshold", edit.PenaltyThreshold), ("$cancelled", edit.Cancelled));
            if (original is not null)
            {
                var changedTime = original.Start != edit.Start || original.End != edit.End;
                var bookings = db.Rows(tx, BookingQuery + " WHERE b.slot=$slot AND b.status IN(0,1)",
                    r => BookingAt(db, tx, r), ("$slot", id));
                foreach (var booking in bookings)
                {
                    if (edit.Cancelled)
                    {
                        db.Run(tx, "UPDATE bookings SET status=3,holds=0,version=version+1 WHERE id=$id", ("$id", booking.Id));
                        AuditBooking(db, tx, booking, actor, "provider-cancel");
                    }
                    else if (changedTime)
                        db.Run(tx, "UPDATE bookings SET rescheduled=1,version=version+1 WHERE id=$id", ("$id", booking.Id));
                    Notify(db, tx, booking.Person.Id, "booking", edit.Name,
                        edit.Cancelled ? "Fitko zrušilo termín." : "Fitko zmenilo údaje termínu.", edit.GymId, id);
                }
            }
            return SlotIn(db, tx, id);
        }, ct);

    private Guid RequireSlotActor(SqliteConnection db, SqliteTransaction tx, Slot slot, Permission permission)
    {
        var actor = Actor(db, tx).Person.Id;
        RequireAccess(db, tx, slot.GymId, actor);
        var permissions = Permissions(db, tx, slot.GymId, actor);
        Rules.Require(Rules.CanManage(permissions, permission) || slot.TrainerId == actor &&
            (permissions & Permission.Coach) != 0, ErrorCode.Forbidden, "PermissionRequired");
        return actor;
    }

    private static void SetPenalty(SqliteConnection db, SqliteTransaction tx, Guid booking,
        DateTimeOffset counted, string reason) =>
        db.Run(tx, "INSERT OR IGNORE INTO penalties VALUES($id,$counted,$reason)",
            ("$id", booking), ("$counted", counted), ("$reason", reason));

    private int AuditBooking(SqliteConnection db, SqliteTransaction tx, Booking booking, Guid actor, string action) =>
        db.Run(tx, "INSERT INTO booking_audit VALUES($id,$version,$actor,$now,$action)",
            ("$id", booking.Id), ("$version", booking.Version + 1), ("$actor", actor), ("$now", Now), ("$action", action));
}
