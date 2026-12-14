using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    private const string ProductQuery = """
        SELECT id,gym,code,name,kind,areas,price_cents,duration,term_unit,entries,discounted,enabled
        FROM membership_products
        """;

    public Task<GymEntryArea[]> GetEntryAreasAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            RequireAccess(db, tx, gymId, Actor(db, tx).Person.Id);
            var names = db.Rows(tx, "SELECT area,name FROM gym_entry_area_names WHERE gym=$gym",
                row => new GymEntryArea((EntryArea)row.Int(0), row.Text(1)), ("$gym", gymId)).ToDictionary(item => item.Area);
            return new[] { EntryArea.Fitness, EntryArea.Hyrox, EntryArea.CrossFit, EntryArea.FightZone, EntryArea.RecoveryRoom }
                .Select((area, index) => names.GetValueOrDefault(area) ?? new(area, index == 0 ? "Bežný vstup" : $"Zóna {index + 1}"))
                .ToArray();
        }, ct);

    public Task SaveEntryAreasAsync(Guid gymId, GymEntryArea[] areas, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.MembershipManage);
            Rules.Require(areas is { Length: > 0 and <= 5 } && areas.All(area => area is not null &&
                MembershipRules.Covers(EntryArea.All, area.Area) && area.Name?.Trim() is { Length: > 0 and <= 80 }) &&
                areas.Select(area => area.Area).Distinct().Count() == areas.Length, ErrorCode.Validation, "InvalidEntryAreaNames");
            foreach (var area in areas)
                SaveEntryAreaName(db, tx, gymId, area.Area, area.Name.Trim());
            return true;
        }, ct);

    internal static void SaveEntryAreaName(SqliteConnection db, SqliteTransaction tx, Guid gymId, EntryArea area, string name) =>
        db.Run(tx, """
            INSERT INTO gym_entry_area_names(gym,area,name) VALUES($gym,$area,$name)
            ON CONFLICT(gym,area) DO UPDATE SET name=excluded.name
            """, ("$gym", gymId), ("$area", area), ("$name", name));

    public Task<MembershipProduct[]> GetMembershipProductsAsync(Guid gymId, CancellationToken ct = default) =>
        Read((db, tx) =>
        {
            var user = Actor(db, tx).Person.Id;
            RequireAccess(db, tx, gymId, user);
            var canManage = Rules.CanManage(Permissions(db, tx, gymId, user), Permission.MembershipManage);
            return db.Rows(tx, ProductQuery + " WHERE gym=$gym AND (enabled=1 OR $manage=1) ORDER BY duration,code",
                ProductAt, ("$gym", gymId), ("$manage", canManage));
        }, ct);

    public Task<MembershipProduct> SaveMembershipProductAsync(Guid gymId, MembershipProduct product, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            RequirePermission(db, tx, gymId, Permission.MembershipManage);
            Rules.Require(product.GymId == gymId, ErrorCode.Validation, "InvalidMembershipProduct");
            MembershipRules.Validate(product);
            var normalized = product with { Code = product.Code.ToLowerInvariant(), Name = product.Name.Trim() };
            var updated = SaveProduct(db, tx, normalized);
            Rules.Require(updated == 1, ErrorCode.Conflict, "InvalidMembershipProduct");
            return normalized;
        }, ct);

    public Task<Entitlement> IssueMembershipAsync(Guid gymId, MembershipIssue request, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = RequirePermission(db, tx, gymId, Permission.MembershipManage);
            Rules.Require(request.OperationId != Guid.Empty, ErrorCode.Validation, "OperationConflict");
            Rules.Require(request.StartsOn != default, ErrorCode.Validation, "InvalidMembershipDates");
            var email = ValidateEmail(request.Email);
            var hash = Hash($"{request.ProductId:D}|{email}|{request.StartsOn:yyyy-MM-dd}|{request.DiscountEligibilityConfirmed}");
            var existing = db.Rows(tx, "SELECT entitlement,request_hash FROM membership_issues WHERE gym=$gym AND operation=$op",
                row => (Id: row.Id(0), Hash: row.Text(1)), ("$gym", gymId), ("$op", request.OperationId)).SingleOrDefault();
            if (existing.Id != Guid.Empty)
            {
                Rules.Require(existing.Hash == hash, ErrorCode.Conflict, "OperationConflict");
                return IssuedEntitlement(db, tx, existing.Id);
            }

            var product = db.Rows(tx, ProductQuery + " WHERE id=$id AND gym=$gym AND enabled=1", ProductAt,
                ("$id", request.ProductId), ("$gym", gymId)).SingleOrDefault() ??
                throw new GymException(ErrorCode.NotFound, "MembershipProductNotFound");
            Rules.Require(!product.Discounted || request.DiscountEligibilityConfirmed, ErrorCode.Validation, "DiscountProofRequired");
            var person = FindPerson(db, tx, email) ?? throw new GymException(ErrorCode.NotFound, "MemberNotFound");
            RequireVerifiedMember(db, tx, gymId, person.Id);
            var (from, until) = MembershipRules.Validity(request.StartsOn, product.Duration, product.TermUnit, GymZone(db, tx, gymId));
            Rules.Require(until > from, ErrorCode.Validation, "InvalidMembershipDates");
            var member = db.Rows(tx, "SELECT id FROM member_records WHERE gym=$gym AND user_id=$user", row => row.Id(0),
                ("$gym", gymId), ("$user", person.Id)).SingleOrDefault();
            if (member == Guid.Empty)
            {
                member = Guid.NewGuid();
                db.Run(tx, "INSERT INTO member_records(id,gym,number,name,user_id) VALUES($id,$gym,$number,$name,$user)",
                    ("$id", member), ("$gym", gymId), ("$number", $"MG-{member:N}"), ("$name", person.Name), ("$user", person.Id));
            }
            var id = Guid.NewGuid();
            db.Run(tx, """
                INSERT INTO entitlements(id,member,name,kind,valid_from,valid_until,enabled,initial,product,areas,price_cents)
                VALUES($id,$member,$name,$kind,$from,$until,1,$initial,$product,$areas,$price)
                """, ("$id", id), ("$member", member), ("$name", product.Name), ("$kind", product.Kind),
                ("$from", from), ("$until", until), ("$initial", product.Entries), ("$product", product.Id),
                ("$areas", product.Areas), ("$price", product.PriceCents));
            db.Run(tx, "INSERT INTO membership_issues VALUES($gym,$op,$id,$actor,$now,$discount,$hash)",
                ("$gym", gymId), ("$op", request.OperationId), ("$id", id), ("$actor", actor), ("$now", Now),
                ("$discount", product.Discounted && request.DiscountEligibilityConfirmed), ("$hash", hash));
            return IssuedEntitlement(db, tx, id);
        }, ct);

    public Task RevokeMembershipAsync(Guid gymId, Guid entitlementId, string reason, CancellationToken ct = default) =>
        Write((db, tx) =>
        {
            var actor = RequirePermission(db, tx, gymId, Permission.MembershipManage);
            var explanation = reason?.Trim();
            Rules.Require(explanation is { Length: > 0 and <= 240 }, ErrorCode.Validation, "ReasonRequired");
            var found = db.Rows(tx, """
                SELECT e.enabled FROM entitlements e JOIN member_records m ON e.member=m.id
                WHERE e.id=$id AND m.gym=$gym
                """, row => (bool?)row.Bool(0), ("$id", entitlementId), ("$gym", gymId)).SingleOrDefault() ??
                throw new GymException(ErrorCode.NotFound, "MembershipNotFound");
            if (!found) return false;
            db.Run(tx, "UPDATE entitlements SET enabled=0 WHERE id=$id", ("$id", entitlementId));
            db.Run(tx, "INSERT INTO membership_revocations VALUES($id,$actor,$now,$reason)",
                ("$id", entitlementId), ("$actor", actor), ("$now", Now), ("$reason", explanation));
            return true;
        }, ct);

    internal static int SaveProduct(SqliteConnection db, SqliteTransaction tx, MembershipProduct product) => db.Run(tx, """
        INSERT INTO membership_products(id,gym,code,name,kind,areas,price_cents,duration,term_unit,entries,discounted,enabled)
        VALUES($id,$gym,$code,$name,$kind,$areas,$price,$duration,$unit,$entries,$discounted,$enabled)
        ON CONFLICT(id) DO UPDATE SET code=excluded.code,name=excluded.name,kind=excluded.kind,areas=excluded.areas,
            price_cents=excluded.price_cents,duration=excluded.duration,term_unit=excluded.term_unit,
            entries=excluded.entries,discounted=excluded.discounted,enabled=excluded.enabled WHERE membership_products.gym=excluded.gym
        """, ("$id", product.Id), ("$gym", product.GymId), ("$code", product.Code), ("$name", product.Name), ("$kind", product.Kind),
        ("$areas", product.Areas), ("$price", product.PriceCents), ("$duration", product.Duration), ("$unit", product.TermUnit),
        ("$entries", product.Entries), ("$discounted", product.Discounted), ("$enabled", product.Enabled));

    private static MembershipProduct ProductAt(SqliteDataReader row) => new(row.Id(0), row.Id(1), row.Text(2), row.Text(3),
        (EntitlementKind)row.Int(4), (EntryArea)row.Int(5), row.Int(6), row.Int(7), (MembershipTermUnit)row.Int(8),
        row.IsDBNull(9) ? null : row.Int(9), row.Bool(10), row.Bool(11));

    private static Entitlement IssuedEntitlement(SqliteConnection db, SqliteTransaction tx, Guid id) =>
        db.Rows(tx, EntitlementQuery + " WHERE e.id=$id", EntitlementAt, ("$id", id)).Single();

    private static string GymZone(SqliteConnection db, SqliteTransaction tx, Guid gym) =>
        db.Rows(tx, "SELECT zone FROM gyms WHERE id=$gym", row => row.Text(0), ("$gym", gym)).Single();

    private static void RequireVerifiedMember(SqliteConnection db, SqliteTransaction tx, Guid gym, Guid user)
    {
        RequireAccess(db, tx, gym, user);
        Rules.Require(db.Count(tx, "SELECT count(*) FROM users WHERE id=$user AND verified=1", ("$user", user)) == 1,
            ErrorCode.Forbidden, "VerifyFirst");
    }
}
