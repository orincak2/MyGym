using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Content;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public static class DemoSeed
{
    public const string Password = "MyGym-demo-26";
    public static Guid Century { get; } = StableId("gym-century");
    public static Guid North { get; } = StableId("gym-north");
    public static Guid Member { get; } = StableId("member");
    public static Guid Trainer { get; } = StableId("trainer");
    public static Guid Client { get; } = StableId("client");
    public static Guid Reception { get; } = StableId("reception");
    public static Guid Admin { get; } = StableId("admin");
    public static Guid Pending { get; } = StableId("pending");
    public static Guid Rejected { get; } = StableId("rejected");
    public static Guid OpenClient { get; } = StableId("open-client");
    public static Guid OtherCoach { get; } = StableId("other-coach");

    public static Guid StableId(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"mygym-demo:{key}")).AsSpan(0, 16));

    public static Action<SqliteConnection, SqliteTransaction> Create(TimeProvider clock) =>
        (db, tx) =>
        {
            var content = new ContentPack();
            var seedVersion = Version(db, tx, "seedVersion");
            var contentVersion = Version(db, tx, "contentVersion");
            if (seedVersion > 1 || contentVersion > content.Manifest.ContentVersion)
                throw new GymException(ErrorCode.StorageFailure, "NewerSchema");

            if (seedVersion == 0)
                SeedWorld(db, tx, clock.GetUtcNow());
            if (Version(db, tx, "membershipCatalogVersion") == 0)
            {
                SeedMembershipCatalog(db, tx);
                MarkVersion(db, tx, "membershipCatalogVersion", 1);
            }
            if (Version(db, tx, "entryAreaNamesVersion") == 0)
            {
                DemoService.SaveEntryAreaName(db, tx, Century, EntryArea.Fitness, "Fitness");
                DemoService.SaveEntryAreaName(db, tx, Century, EntryArea.Hyrox, "HYROX");
                DemoService.SaveEntryAreaName(db, tx, Century, EntryArea.CrossFit, "CrossFit");
                DemoService.SaveEntryAreaName(db, tx, Century, EntryArea.FightZone, "Fight Zone");
                DemoService.SaveEntryAreaName(db, tx, Century, EntryArea.RecoveryRoom, "Recovery Room");
                MarkVersion(db, tx, "entryAreaNamesVersion", 1);
            }
            if (Version(db, tx, "gymOpeningHoursVersion") == 0)
            {
                SeedGymOpeningHours(db, tx);
                MarkVersion(db, tx, "gymOpeningHoursVersion", 1);
            }
            if (contentVersion < content.Manifest.ContentVersion)
                SeedCatalog(db, tx, content, contentVersion);
            if (seedVersion == 0)
            {
                SeedTraining(db, tx, content, clock.GetUtcNow());
                MarkVersion(db, tx, "seedVersion", 1);
            }
        };

    private static int Version(SqliteConnection db, SqliteTransaction tx, string key) =>
        (int)db.Count(tx, "SELECT COALESCE((SELECT CAST(value AS INTEGER) FROM metadata WHERE key=$key),0)", ("$key", key));

    private static void MarkVersion(SqliteConnection db, SqliteTransaction tx, string key, int value) =>
        db.Run(tx, "INSERT INTO metadata VALUES($key,$value) ON CONFLICT(key) DO UPDATE SET value=excluded.value",
            ("$key", key), ("$value", value));

    private static void SeedGymOpeningHours(SqliteConnection db, SqliteTransaction tx)
    {
        var days = Enumerable.Range(1, 7);
        var century = days.Select(day => day <= 5 ? RegularHours(day) : new GymOpeningInterval(day, 8 * 60, 20 * 60)).ToArray();
        var north = days.Select(RegularHours).ToArray();
        const string sql = "UPDATE gyms SET weekly_opening_hours=$hours WHERE id=$gym AND weekly_opening_hours IS NULL";
        db.Run(tx, sql, ("$gym", Century), ("$hours", WireJson.Write(century)));
        db.Run(tx, sql, ("$gym", North), ("$hours", WireJson.Write(north)));

        static GymOpeningInterval RegularHours(int day) => new(day, 6 * 60, 22 * 60);
    }

    private static void SeedWorld(SqliteConnection db, SqliteTransaction tx, DateTimeOffset now)
    {
        InsertGym(Century, "Century Arena", "Ukážkové fitko · Bratislava", "century", false);
        InsertGym(North, "North Gym", "Ukážkové fitko · Žilina", "mygym", true);
        var users = new[]
        {
            (Member, "Martin Horváth", "martin", AccessStatus.Approved, Permission.None),
            (Trainer, "Peter Kováč", "peter", AccessStatus.Approved, Permission.Coach),
            (Client, "Lucia Nováková", "lucia", AccessStatus.Approved, Permission.None),
            (Reception, "Sofia Bieliková", "recepcia", AccessStatus.Approved,
                Permission.AccessApprove | Permission.MembershipPair | Permission.VisitCorrect | Permission.ScheduleManage | Permission.AttendanceManage),
            (Admin, "Eva Urbanová", "spravca", AccessStatus.Approved, Permission.Admin),
            (Pending, "Tomáš Malý", "caka", AccessStatus.Pending, Permission.None),
            (Rejected, "Jana Veselá", "zamietnuta", AccessStatus.Rejected, Permission.None),
            (OpenClient, "Alex Horský", "alex", AccessStatus.Approved, Permission.None),
            (OtherCoach, "Marek Prvý", "marek", AccessStatus.Approved, Permission.Coach)
        };
        foreach (var (id, name, email, status, grants) in users)
        {
            DemoService.InsertUser(db, tx, id, name, email + "@example.test", Password, true);
            db.Run(tx, "INSERT INTO gym_access VALUES($gym,$id,$status)", ("$gym", Century), ("$id", id), ("$status", AccessStatus.Approved));
            db.Run(tx, "INSERT INTO gym_access VALUES($gym,$id,$status)", ("$gym", North), ("$id", id), ("$status", status));
            db.Run(tx, "INSERT INTO active_gym(user_id,gym) VALUES($id,$gym)",
                ("$id", id), ("$gym", status == AccessStatus.Approved ? Century : North));
            if (grants != Permission.None)
                db.Run(tx, "INSERT INTO grants VALUES($gym,$id,$flags)", ("$gym", Century), ("$id", id), ("$flags", grants));
        }
        db.Run(tx, "INSERT INTO coaches(id,trainer,client,gym,started) VALUES($id,$coach,$client,$gym,$start)",
            ("$id", StableId("coach-link")), ("$coach", Trainer), ("$client", Client), ("$gym", Century), ("$start", now.AddDays(-35)));

        var century = ThemeRules.Default(Century) with { Logo = "CA" };
        var north = ThemeRules.Default(North) with
        {
            Light = new("#EDF3F3", "#FFFFFF", "#183234", "#495F60", "#14616A", "#FFFFFF", "#AC1F26", "#C9D8D8"),
            Dark = new("#101A1C", "#1B2A2C", "#F2FFFF", "#B0CFD0", "#166975", "#FFFFFF", "#FDA3A8", "#3C5659"),
            Radius = 14, Logo = "NORTH", FontKey = "System"
        };
        foreach (var theme in new[] { century, north })
            db.Run(tx, "INSERT INTO themes VALUES($gym,1,$body)", ("$gym", theme.GymId), ("$body", WireJson.Write(theme)));

        MemberRecord("martin-century", Century, "CA-0101", "Martin Horváth", Member);
        MemberRecord("martin-north", North, "NG-0101", "Martin Horváth", Member);
        MemberRecord("alex-unlinked", Century, "CA-0102", "Alex Horský", null);
        var (tenFrom, tenUntil) = MembershipRules.Validity(Rules.LocalDate(now, "Europe/Bratislava").AddDays(-15), 60,
            MembershipTermUnit.Days, "Europe/Bratislava");
        Entitlement("martin-century", "count", "PRIME, 10 vstupov", EntitlementKind.Count, tenFrom, tenUntil, 10);
        Entitlement("martin-century", "expired", "Minulá permanentka", EntitlementKind.Time, now.AddDays(-80), now.AddDays(-20), null);
        Entitlement("martin-century", "empty", "Vyčerpané vstupy", EntitlementKind.Count, now.AddDays(-10), now.AddDays(80), 0);
        Entitlement("martin-north", "time", "Mesačná permanentka", EntitlementKind.Time, now.AddDays(-5), now.AddDays(25), null);
        Entitlement("alex-unlinked", "unlinked", "Permanentka na spárovanie", EntitlementKind.Count, now.AddDays(-5), now.AddDays(60), 5);
        for (var i = 1; i <= 5; i++)
        {
            var entry = now.AddDays(-i * 2).AddHours(-1);
            var exit = i == 2 ? null : (DateTimeOffset?)entry.AddMinutes(55 + i * 6);
            db.Run(tx, "INSERT INTO visits(id,user_id,gym,pass,entry,exit,closed,source,version) VALUES($id,$user,$gym,NULL,$entry,$exit,$closed,$source,1)",
                ("$id", StableId($"visit-{i}")), ("$user", Member), ("$gym", Century), ("$entry", entry),
                ("$exit", exit), ("$closed", exit ?? entry.AddDays(1)),
                ("$source", exit.HasValue ? ExitSource.Manual : ExitSource.DayBoundaryUnknownExit));
        }
        Slot("yoga", Century, "Joga", SlotKind.Group, Trainer, now.AddHours(5), 10);
        Slot("spinning", Century, "Spinning", SlotKind.Group, Trainer, now.AddDays(1), 1);
        Slot("sauna", Century, "Sauna", SlotKind.Service, null, now.AddDays(1).AddHours(1), 1);
        Slot("mobility", Century, "Mobilita", SlotKind.Group, Trainer, now.AddDays(2), 8);
        Slot("north", North, "Kondičný tréning", SlotKind.Group, null, now.AddDays(1), 8);
        Slot("past", Century, "Joga", SlotKind.Group, Trainer, now.AddDays(-3), 8);
        Booking("spinning", Client, "full", Attendance.Unknown);
        Booking("sauna", OpenClient, "full", Attendance.Unknown);
        Booking("yoga", Member, "next", Attendance.Unknown);
        Booking("past", Member, "past", Attendance.Unknown);

        void InsertGym(Guid id, string name, string address, string icon, bool approval) =>
            db.Run(tx, "INSERT INTO gyms(id,name,zone,address,icon,approval) VALUES($id,$name,'Europe/Bratislava',$address,$icon,$approval)",
                ("$id", id), ("$name", name), ("$address", address), ("$icon", icon), ("$approval", approval));
        void MemberRecord(string key, Guid gym, string number, string name, Guid? user) =>
            db.Run(tx, "INSERT INTO member_records VALUES($id,$gym,$number,$name,$user)",
                ("$id", StableId(key)), ("$gym", gym), ("$number", number), ("$name", name), ("$user", user));
        void Entitlement(string member, string key, string name, EntitlementKind kind, DateTimeOffset from,
            DateTimeOffset to, int? initial) => db.Run(tx, "INSERT INTO entitlements(id,member,name,kind,valid_from,valid_until,enabled,initial) VALUES($id,$member,$name,$kind,$from,$to,1,$initial)",
                ("$id", StableId(key)), ("$member", StableId(member)), ("$name", name), ("$kind", kind),
                ("$from", from), ("$to", to), ("$initial", initial));
        void Slot(string key, Guid gym, string name, SlotKind kind, Guid? trainer, DateTimeOffset start, int capacity) =>
            db.Run(tx, "INSERT INTO slots VALUES($id,$gym,$name,$kind,$start,$end,$deadline,$trainer,$capacity,2,1,0)",
                ("$id", StableId("slot-" + key)), ("$gym", gym), ("$name", name), ("$kind", kind), ("$start", start),
                ("$end", start.AddHours(1)), ("$deadline", start.AddHours(-2)), ("$trainer", trainer), ("$capacity", capacity));
        void Booking(string slot, Guid owner, string key, Attendance attendance) =>
            db.Run(tx, "INSERT INTO bookings(id,slot,user_id,status,kind,reasons,attendance,holds) VALUES($id,$slot,$owner,1,0,0,$att,1)",
                ("$id", StableId($"booking-{slot}-{key}")), ("$slot", StableId("slot-" + slot)), ("$owner", owner), ("$att", attendance));
    }

    private static void SeedMembershipCatalog(SqliteConnection db, SqliteTransaction tx)
    {
        const EntryArea hybrid = EntryArea.Hyrox | EntryArea.CrossFit | EntryArea.FightZone;
        const EntryArea prime = EntryArea.Fitness | hybrid;
        var products = new MembershipProduct[]
        {
            Product("prime-entry-discount", "Vstup PRIME (zľavnený)", prime, 500, 1, MembershipTermUnit.Days, 1, true),
            Product("hybrid-entry", "Vstup HYBRID", hybrid, 500, 1, MembershipTermUnit.Days, 1),
            Product("prime-month", "Mesačná PRIME", prime, 4900, 1, MembershipTermUnit.Months),
            Product("prime-month-discount", "Mesačná PRIME (zľavnená)", prime, 4200, 1, MembershipTermUnit.Months, discounted: true),
            Product("hybrid-month", "Mesačná HYBRID", hybrid, 3500, 1, MembershipTermUnit.Months),
            Product("vitality-month", "Mesačná VITALITY", EntryArea.All, 5900, 1, MembershipTermUnit.Months),
            Product("prime-quarter", "3-mesačná PRIME", prime, 13000, 3, MembershipTermUnit.Months),
            Product("prime-year", "Ročná PRIME", prime, 45000, 12, MembershipTermUnit.Months),
            Product("prime-10", "PRIME, 10 vstupov", prime, 5900, 60, MembershipTermUnit.Days, 10)
        };
        foreach (var product in products) DemoService.SaveProduct(db, tx, product);
        var ten = products.Single(product => product.Code == "prime-10");
        db.Run(tx, "UPDATE entitlements SET product=$product,name=$name,areas=$areas,price_cents=$price WHERE id=$id AND product IS NULL",
            ("$product", ten.Id), ("$name", ten.Name), ("$areas", ten.Areas), ("$price", ten.PriceCents), ("$id", StableId("count")));
        db.Run(tx, "UPDATE grants SET permissions=permissions | $grant WHERE gym=$gym AND user_id=$user",
            ("$grant", Permission.MembershipManage | Permission.EntryConfirm), ("$gym", Century), ("$user", Reception));
        DemoService.SavePartnerOffer(db, tx, Century, EntryPartner.MultiSport,
            new("demo-century-multisport", EntryArea.Fitness, PartnerProofFormat.OfficialApp | PartnerProofFormat.PhysicalCard, true));
        DemoService.SavePartnerOffer(db, tx, Century, EntryPartner.UpBalansea,
            new("demo-century-upbalansea", EntryArea.Fitness, PartnerProofFormat.OfficialApp, true));

        static MembershipProduct Product(string code, string name, EntryArea areas, int price, int duration,
            MembershipTermUnit unit, int? entries = null, bool discounted = false) =>
            new(StableId("century-product-" + code), Century, code, name, entries is null ? EntitlementKind.Time : EntitlementKind.Count,
                areas, price, duration, unit, entries, discounted, true);
    }

    private static void SeedCatalog(SqliteConnection db, SqliteTransaction tx, ContentPack pack, int previousVersion)
    {
        foreach (var exercise in pack.Exercises)
        {
            DemoService.InsertExercise(db, tx, exercise);
            if (previousVersion is 1 or 2)
                db.Run(tx, """
                    UPDATE exercises SET body=json_set(body,'$.description',$description,'$.steps',json($steps))
                    WHERE id=$id AND owner IS NULL
                    """, ("$description", exercise.Description), ("$steps", WireJson.Write(exercise.Steps)), ("$id", exercise.Id));
            if (previousVersion == 1)
                db.Run(tx, """
                    UPDATE exercises SET body=json_set(body,'$.targetGroup',$group,'$.focus',json($focus))
                    WHERE id=$id AND owner IS NULL
                    """, ("$group", exercise.TargetGroup), ("$focus", WireJson.Write(exercise.Focus!)), ("$id", exercise.Id));
        }

        // V3 changes instructions only. Do not reseed equipment or restore deleted options on a V2 upgrade.
        if (previousVersion == 2)
        {
            MarkVersion(db, tx, "contentVersion", pack.Manifest.ContentVersion);
            return;
        }

        var equipment = new (string Key, string Name, string Kind, LoadUnit Unit)[]
        {
            ("press","Leg press 01","Leg press",LoadUnit.Kg), ("extension","Predkopávanie 01","Predkopávanie",LoadUnit.Kg),
            ("curl","Zakopávanie v ľahu 01","Zakopávanie",LoadUnit.Kg), ("seatedcurl","Zakopávanie v sede 01","Zakopávanie",LoadUnit.Kg),
            ("abductor","Abduktor 01","Roznožovanie",LoadUnit.Kg), ("adductor","Adduktor 01","Prinožovanie",LoadUnit.Kg),
            ("calf","Lýtkový stroj v sede","Výpony",LoadUnit.Kg), ("shoulder","Tlak na ramená 01","Tlak",LoadUnit.Kg),
            ("bar","Veľká činka","Činka",LoadUnit.Kg), ("rack","Stojan","Stojan",LoadUnit.None),
            ("bench","Rovná lavička","Lavička",LoadUnit.None), ("incline","Nastaviteľná lavička","Lavička",LoadUnit.None),
            ("plate","Kotúč","Kotúč",LoadUnit.Kg), ("mat","Podložka","Podložka",LoadUnit.None),
            ("dumbbells","Jednoručky","Jednoručky",LoadUnit.Kg), ("kettlebell","Kettlebell","Kettlebell",LoadUnit.Kg),
            ("cable","Dvojitá kladka","Kladka",LoadUnit.Kg), ("lat","Horná kladka 01","Kladka",LoadUnit.Kg),
            ("row","Spodná kladka 01","Kladka",LoadUnit.Kg), ("pullup","Hrazda","Hrazda",LoadUnit.None),
            ("dips","Bradlá","Bradlá",LoadUnit.None), ("assist","Stroj na zhyby s dopomocou","Dopomoc",LoadUnit.Kg),
            ("treadmill","Bežecký pás 01","Pás",LoadUnit.None), ("bands","Odporové gumy","Gumy",LoadUnit.Level),
            ("rope","Švihadlo","Švihadlo",LoadUnit.None), ("bike","Stacionárny bicykel","Bicykel",LoadUnit.None),
            ("stepmill","Schodový trenažér","Schody",LoadUnit.None), ("elliptical","Eliptický trenažér","Orbitrek",LoadUnit.None),
            ("ball","Fitlopta","Lopta",LoadUnit.None), ("box","Plyometrická debna","Debna",LoadUnit.None),
            ("medicine","Medicinbal","Lopta",LoadUnit.Kg), ("smith","Smithov stroj","Stroj",LoadUnit.Kg),
            ("hack","Hack drep 01","Stroj",LoadUnit.Kg),
            ("decline","Lavička so záporným sklonom","Lavička",LoadUnit.None),
            ("lateral","Stroj na upažovanie","Upažovanie",LoadUnit.Kg),
            ("scott","Scottova lavička","Lavička",LoadUnit.None),
            ("roman","Šikmá lavica 45°","Lavica",LoadUnit.None),
            ("slings","Závesné opierky","Opierky",LoadUnit.None),
            ("tower","Veža s opierkami","Veža",LoadUnit.None),
            ("alternatingpress","Nezávislý leg press","Leg press",LoadUnit.Kg),
            ("horizontalpress","Horizontálny leg press","Leg press",LoadUnit.Kg),
            ("standingcalf","Lýtkový stroj v stoji","Výpony",LoadUnit.Kg),
            ("belt","Záťažový opasok","Opasok",LoadUnit.None)
        };
        foreach (var gym in new[] { Century, North })
        {
            foreach (var item in equipment)
            {
                if (gym == North && item.Key is "calf" or "abductor" or "assist" or "seatedcurl" or "dips" or "hack"
                    or "decline" or "alternatingpress" or "tower" or "standingcalf")
                    continue;
                var name = gym == North && item.Key == "press" ? "Leg press North" : item.Name;
                db.Run(tx, "INSERT OR IGNORE INTO equipment VALUES($id,$gym,$name,$kind,$unit,'',0,1)",
                    ("$id", EquipmentId(gym, item.Key)), ("$gym", gym), ("$name", name),
                    ("$kind", item.Kind), ("$unit", item.Unit));
            }
            foreach (var option in pack.Options)
            {
                var ids = option.Components.Select(key => EquipmentId(gym, key)).ToArray();
                if (ids.Any(id => db.Count(tx, "SELECT count(*) FROM equipment WHERE id=$id", ("$id", id)) == 0))
                    continue;
                // Preserve manual options, including unverified ones with the same components.
                if (db.Count(tx, "SELECT count(*) FROM options WHERE id=$id OR (gym=$gym AND exercise=$exercise AND signature=$signature)",
                    ("$id", OptionId(gym, option.ExerciseId)), ("$gym", gym), ("$exercise", option.ExerciseId),
                    ("$signature", string.Join(",", ids.Order()))) == 0)
                    DemoService.InsertOption(db, tx, OptionId(gym, option.ExerciseId), gym, option.ExerciseId, ids, true);
            }
            if (previousVersion > 0) continue;
            foreach (var e in pack.Exercises.Where(e => e.Curated))
                db.Run(tx, "INSERT OR IGNORE INTO gym_selection VALUES($gym,$exercise)", ("$gym", gym), ("$exercise", e.Id));
        }
        MarkVersion(db, tx, "contentVersion", pack.Manifest.ContentVersion);
    }

    private static readonly Dictionary<Guid, string> EquipmentImages = new[] { Century, North }
        .SelectMany(gym => new[] { "bar", "bench", "incline", "decline", "dumbbells", "rack", "cable", "lat",
            "row", "mat", "press", "treadmill", "curl", "extension", "seatedcurl", "abductor", "adductor",
            "hack", "shoulder", "bike", "rope", "stepmill", "elliptical" }.Select(key => (gym, key)))
        .ToDictionary(x => EquipmentId(x.gym, x.key), x => x.key);

    internal static string? EquipmentImage(Guid id) => EquipmentImages.GetValueOrDefault(id);

    private static Guid EquipmentId(Guid gym, string key) => StableId($"equipment-{gym:D}-{key}");
    private static Guid OptionId(Guid gym, Guid exercise) => StableId($"option-{gym:D}-{exercise:D}");

    private static void SeedTraining(SqliteConnection db, SqliteTransaction tx, ContentPack content, DateTimeOffset now)
    {
        OptionSnapshot Experiment(string id, Guid gym)
        {
            var exercise = content.Exercises.Single(e => e.SourceId == id);
            return Rules.Snapshot(DemoService.OptionsIn(db, tx, gym, exercise).First(option => option.Verified));
        }
        var press = Experiment("0739", Century);
        var alternate = Experiment("0043", Century);
        var push = Experiment("0289", Century);
        var pull = Experiment("0861", Century);
        var treadmill = Experiment("0684", Century);
        var rows = new[] { new SetTarget(SetKind.Work, Side.Both, new(10, 10), new(60, 60), RestSeconds: 90),
            new SetTarget(SetKind.Work, Side.Both, new(8, 12), new(55, 65), RestSeconds: 90) };
        var items = new[]
        {
            new PlanItem(StableId("seed-press"), press, rows, [new(alternate, [])], null),
            new PlanItem(StableId("seed-push"), push, [new(SetKind.Work, Side.SharedDumbbells, new(8, 8), new(10, 10))], [], "A"),
            new PlanItem(StableId("seed-pull"), pull, [new(SetKind.Work, Side.Both, new(10, 10), new(30, 30))], [], "A"),
            new PlanItem(StableId("seed-run"), treadmill, [new(SetKind.Work, Side.Both, Seconds: new(300, 300))], [], null)
        };
        var full = new PlanDocument("Celé telo", [new(StableId("day-one"), "Deň A", items)]);
        DemoService.NewPlan(db, tx, StableId("member-plan"), StableId("member-plan-v1"), Member, Member, full, null, now);
        DemoService.NewPlan(db, tx, StableId("upper-plan"), StableId("upper-plan-v1"), Member, Member,
            new("Vrch tela", [new(StableId("upper-day"), "Deň A", items.Skip(1).Take(2).ToArray())]), null, now);
        DemoService.NewPlan(db, tx, StableId("legs-plan"), StableId("legs-plan-v1"), Member, Member,
            new("Nohy", [new(StableId("legs-day"), "Deň A", [items[0],items[3]])]), null, now);
        var coachPlan = DemoService.NewPlan(db, tx, StableId("coach-plan"), StableId("coach-plan-v1"), Trainer, Trainer,
            full with { Days = [.. full.Days, new(StableId("day-two"), "Deň B", [items[1], items[2], items[3]])] }, null, now);
        db.Run(tx, "INSERT INTO plan_assignments(id,coach,trainer,client,plan_id,version_id,assigned_at) VALUES($id,$coach,$trainer,$client,$plan,$version,$assigned)",
            ("$id", StableId("seed-assignment")), ("$coach", StableId("coach-link")), ("$trainer", Trainer), ("$client", Client),
            ("$plan", coachPlan.Id), ("$version", coachPlan.VersionId), ("$assigned", now));

        for (var i = 1; i <= 6; i++)
        {
            var gym = i % 2 == 0 ? North : Century;
            SeedWorkout(Member, Member, i, gym, i == 3 ? alternate : Experiment("0739", gym));
        }
        SeedWorkout(Client, Trainer, 9, North, Experiment("0739", North));

        void SeedWorkout(Guid owner, Guid actor, int day, Guid gym, OptionSnapshot option)
        {
            var start = now.AddDays(-day);
            var id = StableId($"seed-workout-{owner:D}-{day}");
            var item = new WorkoutItem(StableId($"seed-item-{day}"), option.ExerciseId, option, [], [], null);
            var sets = new[]
            {
                new PerformedSet(StableId($"seed-warmup-{day}"), item.Id, option.ExerciseId, option, 1,
                    new(new(10, 20_000), SetKind.Warmup, Side.Both)),
                new PerformedSet(StableId($"seed-work-{day}"), item.Id, option.ExerciseId, option, 2,
                    new(new(10, 67_500-day*2_500), SetKind.Work, Side.Both, 15))
            };
            DemoService.InsertWorkout(db, tx, new(id, actor, owner, gym, gym == Century ? "Century Arena" : "North Gym",
                "Europe/Bratislava", "Nohy", Rules.LocalDate(start, "Europe/Bratislava"), start, start.AddMinutes(25),
                null, [item], sets, null, 1));
        }
    }
}
