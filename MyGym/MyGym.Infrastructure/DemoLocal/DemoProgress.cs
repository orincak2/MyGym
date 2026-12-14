using System.Runtime.CompilerServices;
using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.DemoLocal;

public sealed partial class DemoService
{
    // Serializované prístupom k jednej databáze. V pamäti ostávajú len ID trofejí, nie cudzie tréningy.
    private sealed record EarnedIndex(long Revision, DateOnly Day, string[] Ids);
    private static readonly ConditionalWeakTable<SqliteDatabase, Dictionary<Guid, EarnedIndex>> Indexes = new();
    public Task<ProfileProgress> GetProfileProgressAsync(CancellationToken ct = default) => Read((db, tx) =>
    {
        var session = Actor(db, tx);
        var me = session.Person.Id;
        var today = Rules.LocalDate(Now, session.GymId is Guid gym ? GymIn(db, tx, gym, me).TimeZoneId : "UTC");
        var catalog = db.Rows(tx, "SELECT body FROM exercises", r => WireJson.Read<Exercise>(r.Text(0)))
            .ToDictionary(e => e.Id);
        ProfileProgress Calculate(Guid owner) => ProfileCalculator.Calculate(
            db.Rows(tx, "SELECT body FROM workouts WHERE owner=$owner", r => WireJson.Read<Workout>(r.Text(0)),
                ("$owner", owner)), catalog, today);
        var personal = Calculate(me);
        var owners = db.Rows(tx, "SELECT owner, sum(version) FROM workouts GROUP BY owner",
            r => (Id: r.Id(0), Revision: r.GetInt64(1)));
        const int minimum = 10;
        if (owners.Length < minimum) return personal;

        var index = Indexes.GetOrCreateValue(database);
        var counts = new Dictionary<string, int>();
        var participants = 0;
        foreach (var owner in owners)
        {
            ct.ThrowIfCancellationRequested();
            if (owner.Id == me || !index.TryGetValue(owner.Id, out var item) ||
                item.Revision != owner.Revision || item.Day != today)
            {
                var progress = owner.Id == me ? personal : Calculate(owner.Id);
                item = new(owner.Revision, today, progress.Trophies.Where(t => t.EarnedOn.HasValue).Select(t => t.Id).ToArray());
                index[owner.Id] = item;
            }
            if (item.Ids.Length == 0) continue;
            participants++;
            foreach (var id in item.Ids) counts[id] = counts.GetValueOrDefault(id) + 1;
        }
        if (participants < minimum) return personal;
        return personal with { Trophies = personal.Trophies.Select(t => t with
            { CommunityPercent = decimal.Round(100m * counts.GetValueOrDefault(t.Id) / participants, 1) }).ToArray() };
    }, ct);
}
