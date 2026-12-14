#if DEBUG
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    // Čisto lokálny náhľad rozloženia. Nemá prístup k úložisku ani k účtu.
    private static ProfileProgress ProfileExample(DateOnly today)
    {
        var exercises = new Dictionary<Guid, Exercise>();
        var history = new List<Workout>();
        var owner = Guid.NewGuid();
        var gym = Guid.NewGuid();
        var samples = new (string Group, string Id, string Name)[]
        {
            ("Hrudník", "0025", "Bench press s veľkou činkou"),
            ("Chrbát", "0652", "Zhyb nadhmatom"),
            ("Ramená", "0091", "Tlak veľkej činky nad hlavu v sede"),
            ("Ruky", "0313", "Kladivový zdvih s jednoručkami"),
            ("Brucho", "0002", "Bočný úklon na 45-stupňovej lavici")
        };
        foreach (var (group, id, name) in samples)
        {
            var key = Guid.NewGuid();
            exercises[key] = new(key, id, name, "", "", [], group, "", "",
                id == "0652" ? MeasurementScheme.Bodyweight : MeasurementScheme.ExternalLoad, Side.Both, true, null);
        }
        for (var i = 0; i < 38; i++)
        {
            var day = today.AddDays(-1 - i * 2);
            var sets = new List<PerformedSet>();
            foreach (var e in exercises.Values)
            {
                var load = e.SourceId switch
                {
                    "0025" when i % 3 == 0 => i == 0 ? 100000 : 60000,
                    "0652" when i % 2 == 0 => 0,
                    "0091" when i is 1 or 5 or 18 or 27 => 35000,
                    "0313" when i % 4 == 1 => 12000,
                    "0002" when i is 4 or 19 or 25 => 5000,
                    _ => -1
                };
                if (load < 0) continue;
                var option = new OptionSnapshot(e.Id, e.Id, e.Name, "", load == 0 ? LoadUnit.None : LoadUnit.Kg,
                    e.Scheme, Side.Both);
                for (int n = 1; n <= 3; n++)
                    sets.Add(new(Guid.NewGuid(), e.Id, e.Id, option, n,
                        new(new(load == 100000 ? 1 : 8, load == 0 ? null : load), SetKind.Work, Side.Both)));
            }
            if (sets.Count > 0) history.Add(new(Guid.NewGuid(), owner, owner, gym, "", "UTC", "", day, null,
                null, Guid.NewGuid(), [], sets.ToArray(), null, 1));
        }
        return ProfileCalculator.Calculate(history, exercises, today);
    }
}
#endif
