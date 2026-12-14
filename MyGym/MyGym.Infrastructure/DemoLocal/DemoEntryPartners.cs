using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    public Task<EntryPartnerOffer[]> GetEntryPartnersAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequireAccess(db, tx, gymId, Actor(db, tx).Person.Id);
            return db.Rows(tx, "SELECT partner,areas,formats FROM entry_partner_offers WHERE gym=$gym AND enabled=1 ORDER BY partner",
                row => new EntryPartnerOffer((EntryPartner)row.Int(0), (EntryArea)row.Int(1), (PartnerProofFormat)row.Int(2)),
                ("$gym", gymId));
        }, ct);

    public Task<EntryPartnerSettings?> GetEntryPartnerSettingsAsync(Guid gymId, EntryPartner partner, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.Admin);
            return db.Rows(tx, """
                SELECT venue_ref,areas,formats,enabled FROM entry_partner_offers WHERE gym=$gym AND partner=$partner
                """, row => new EntryPartnerSettings(row.Text(0), (EntryArea)row.Int(1), (PartnerProofFormat)row.Int(2), row.Bool(3)),
                ("$gym", gymId), ("$partner", partner)).SingleOrDefault();
        }, ct);

    public Task SaveEntryPartnerAsync(Guid gymId, EntryPartner partner, EntryPartnerSettings settings, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.Admin);
            var venue = settings.VenueReference?.Trim();
            Rules.Require(Enum.IsDefined(partner) && venue is { Length: > 0 and <= 120 } && !venue.Any(char.IsControl) &&
                MembershipRules.AreasValid(settings.Areas) && settings.Formats != PartnerProofFormat.None &&
                (settings.Formats & ~(PartnerProofFormat.OfficialApp | PartnerProofFormat.PhysicalCard)) == 0 &&
                (partner != EntryPartner.UpBalansea || settings.Formats == PartnerProofFormat.OfficialApp),
                ErrorCode.Validation, "InvalidPartnerOffer");
            return SavePartnerOffer(db, tx, gymId, partner, settings with { VenueReference = venue! });
        }, ct);

    public Task<Visit> ConfirmPartnerEntryAsync(Guid gymId, PartnerEntryConfirmation request, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var staff = RequirePermission(db, tx, gymId, Permission.EntryConfirm);
            var user = FindPerson(db, tx, ValidateEmail(request.Email)) ?? throw new GymException(ErrorCode.NotFound, "MemberNotFound");
            RequireVerifiedMember(db, tx, gymId, user.Id);
            return RecordPartnerEntry(db, tx, gymId, user.Id, request, staff, simulated: false);
        }, ct);

    public Task<Visit> SimulatePartnerEntryAsync(Guid gymId, PartnerDemoEntry request, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var user = Actor(db, tx).Person;
            RequireAccess(db, tx, gymId, user.Id);
            return RecordPartnerEntry(db, tx, gymId, user.Id,
                new(request.OperationId, user.Email, request.Partner, request.Area, PartnerProofFormat.OfficialApp, null), user.Id, simulated: true);
        }, ct);

    private Visit RecordPartnerEntry(SqliteConnection db, SqliteTransaction tx, Guid gymId, Guid userId, PartnerEntryConfirmation request,
        Guid actor, bool simulated)
    {
        var receipt = request.ReceiptReference?.Trim();
        if (receipt?.Length == 0) receipt = null;
        Rules.Require(request.OperationId != Guid.Empty && Enum.IsDefined(request.Partner) &&
            request.Format is PartnerProofFormat.OfficialApp or PartnerProofFormat.PhysicalCard &&
            (receipt is null || receipt.Length <= 128 && !receipt.Any(char.IsControl)), ErrorCode.Validation, "InvalidPartnerConfirmation");
        var hash = Hash($"{gymId:D}|{userId:D}|{(int)request.Partner}|{(int)request.Area}|{(int)request.Format}|{receipt}");
        var source = simulated ? "partner-demo" : "partner";
        if (FindVisitEvent(db, tx, source, request.OperationId, hash) is { } repeated)
            return repeated;

        var offer = db.Rows(tx, """
            SELECT venue_ref,areas,formats FROM entry_partner_offers WHERE gym=$gym AND partner=$partner AND enabled=1
            """, row => (Venue: row.Text(0), Areas: (EntryArea)row.Int(1), Formats: (PartnerProofFormat)row.Int(2)),
            ("$gym", gymId), ("$partner", request.Partner)).SingleOrDefault();
        Rules.Require(offer.Venue is not null, ErrorCode.NotConfigured, "EntryPartnerNotConfigured");
        Rules.Require(MembershipRules.Covers(offer.Areas, request.Area), ErrorCode.Forbidden, "EntryAreaNotCovered");
        Rules.Require((offer.Formats & request.Format) == request.Format, ErrorCode.Validation, "PartnerProofNotAccepted");
        var now = Now;
        var day = Rules.LocalDate(now, GymZone(db, tx, gymId));
        if (receipt is not null)
            Rules.Require(db.Count(tx, """
                SELECT count(*) FROM partner_entries WHERE partner=$partner AND (venue_ref=$venue OR gym=$gym) AND receipt_ref=$receipt
                """, ("$partner", request.Partner), ("$venue", offer.Venue), ("$gym", gymId), ("$receipt", receipt)) == 0,
                ErrorCode.Conflict, "PartnerReceiptUsed");

        Rules.Require(db.Count(tx, """
            SELECT count(*) FROM partner_entries WHERE partner=$partner AND user_id=$user AND local_day=$day AND simulated=$demo
            """, ("$partner", request.Partner), ("$user", userId), ("$day", day), ("$demo", simulated)) == 0,
            ErrorCode.Conflict, "PartnerDailyEntryUsed");
        CloseDayBoundaries(db, tx, userId, gymId);
        RequireNoOpenVisit(db, tx, userId, gymId);
        var visit = RecordEntry(db, tx, gymId, userId, null, request.Area, actor, now);
        db.Run(tx, """
            INSERT INTO partner_entries(visit,gym,user_id,partner,venue_ref,local_day,format,receipt_ref,simulated)
            VALUES($visit,$gym,$user,$partner,$venue,$day,$format,$receipt,$demo)
            """, ("$visit", visit), ("$gym", gymId), ("$user", userId), ("$partner", request.Partner),
            ("$venue", offer.Venue), ("$day", day), ("$format", request.Format), ("$receipt", receipt), ("$demo", simulated));
        RecordVisitEvent(db, tx, source, request.OperationId, hash, visit);
        return VisitIn(db, tx, visit);
    }

    internal static int SavePartnerOffer(SqliteConnection db, SqliteTransaction tx, Guid gymId, EntryPartner partner,
        EntryPartnerSettings settings) => db.Run(tx, """
        INSERT INTO entry_partner_offers(gym,partner,venue_ref,areas,formats,enabled)
        VALUES($gym,$partner,$venue,$areas,$formats,$enabled)
        ON CONFLICT(gym,partner) DO UPDATE SET venue_ref=excluded.venue_ref,areas=excluded.areas,
            formats=excluded.formats,enabled=excluded.enabled
        """, ("$gym", gymId), ("$partner", partner), ("$venue", settings.VenueReference), ("$areas", settings.Areas),
        ("$formats", settings.Formats), ("$enabled", settings.Enabled));
}
