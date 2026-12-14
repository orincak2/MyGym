using MyGym.Core;
using static MyGym.Core.TrophyGrade;

namespace MyGym.Application;

public static class ProfileCalculator
{
    private static readonly string[] Groups = ["Hrudník", "Chrbát", "Ramená", "Ruky", "Brucho", "Nohy", "Krk"];
    private enum Metric
    {
        Sessions, WeekDays, Streak, Sets, AllSets, Exercises, Reps, AllReps, Volume, AllVolume,
        Bench, Squat, Deadlift, Press, Pullups, Variety, Legs, Balance, Mixed, Planned,
        Minutes, Kilometers, AllKilometers, Unlocked
    }

    private sealed record Goal(string Id, TrophyGrade Grade, string Title, string Description, Metric Metric,
        int Target, string Unit = "");
    private static readonly Goal[] Goals =
    [
        new("start", Bronze, "Prvý krok", "Dokonči prvý tréning.", Metric.Sessions, 1),
        new("five", Bronze, "Päťka", "Dokonči 5 tréningov.", Metric.Sessions, 5),
        new("ten", Bronze, "Dvojciferný počet", "Dokonči 10 tréningov.", Metric.Sessions, 10),
        new("quarter", Bronze, "Prvá štvrťstovka", "Dokonči 25 tréningov.", Metric.Sessions, 25),
        new("fifty", Silver, "Polstovka", "Dokonči 50 tréningov.", Metric.Sessions, 50),
        new("hundred", Silver, "Stálica", "Dokonči 100 tréningov.", Metric.Sessions, 100),
        new("veteran", Gold, "Veterán", "Dokonči 250 tréningov.", Metric.Sessions, 250),
        new("week", Bronze, "Dobrý týždeň", "Cvič v 3 rôzne dni jedného týždňa.", Metric.WeekDays, 3),
        new("month", Bronze, "V rytme", "Cvič aspoň raz týždenne 4 týždne po sebe.", Metric.Streak, 4),
        new("quarterly", Silver, "Celá sezóna", "Cvič aspoň raz týždenne 12 týždňov po sebe.", Metric.Streak, 12),
        new("halfyear", Silver, "Pol roka v pohybe", "Cvič aspoň raz týždenne 26 týždňov po sebe.", Metric.Streak, 26),
        new("year", Gold, "Rok s MyGym", "Cvič aspoň raz týždenne 52 týždňov po sebe.", Metric.Streak, 52),
        new("sets5", Bronze, "Rozbeh", "Zaznamenaj 5 pracovných sérií v tréningu.", Metric.Sets, 5),
        new("sets15", Silver, "Pätnástka", "Zaznamenaj 15 pracovných sérií v tréningu.", Metric.Sets, 15),
        new("sets100", Bronze, "Stovka sérií", "Nazbieraj 100 pracovných sérií.", Metric.AllSets, 100),
        new("sets1000", Gold, "Tisícka sérií", "Nazbieraj 1 000 pracovných sérií.", Metric.AllSets, 1000),
        new("ex5", Bronze, "Pestrý tréning", "Vyskúšaj 5 rôznych cvikov v jednom tréningu.", Metric.Exercises, 5),
        new("ex20", Gold, "Veľký okruh", "Zaznamenaj 20 rôznych cvikov v jednom tréningu.", Metric.Exercises, 20),
        new("reps100", Bronze, "Sto opakovaní", "Nazbieraj 100 opakovaní v jednom tréningu.", Metric.Reps, 100),
        new("reps10k", Silver, "Desaťtisíc", "Nazbieraj spolu 10 000 opakovaní.", Metric.AllReps, 10000),
        new("ton", Bronze, "Prvá tona", "Zdvihni spolu 1 000 kg v jednom tréningu.", Metric.Volume, 1000, "kg"),
        new("tons5", Silver, "Päť ton", "Zdvihni spolu 5 000 kg v jednom tréningu.", Metric.Volume, 5000, "kg"),
        new("tons10", Gold, "Desať ton", "Zdvihni spolu 10 000 kg v jednom tréningu.", Metric.Volume, 10000, "kg"),
        new("all10", Bronze, "Prvých desať ton", "Nazbieraj celkový objem 10 000 kg.", Metric.AllVolume, 10000, "kg"),
        new("all50", Silver, "Päťdesiat ton", "Nazbieraj celkový objem 50 000 kg.", Metric.AllVolume, 50000, "kg"),
        new("all100", Silver, "Sto ton", "Nazbieraj celkový objem 100 000 kg.", Metric.AllVolume, 100000, "kg"),
        new("million", Gold, "Miliónový objem", "Nazbieraj celkový objem 1 000 000 kg.", Metric.AllVolume, 1000000, "kg"),
        new("bench40", Bronze, "Na lavičke", "Bench press s veľkou činkou aspoň 40 kg.", Metric.Bench, 40, "kg"),
        new("bench60", Silver, "Šesťdesiatka", "Bench press s veľkou činkou aspoň 60 kg.", Metric.Bench, 60, "kg"),
        new("bench100", Gold, "Klub 100", "Bench press s veľkou činkou aspoň 100 kg.", Metric.Bench, 100, "kg"),
        new("squat60", Bronze, "Pevný základ", "Drep s veľkou činkou aspoň 60 kg.", Metric.Squat, 60, "kg"),
        new("squat100", Silver, "Stovka v drepe", "Drep s veľkou činkou aspoň 100 kg.", Metric.Squat, 100, "kg"),
        new("dead100", Silver, "Zo zeme", "Mŕtvy ťah s veľkou činkou aspoň 100 kg.", Metric.Deadlift, 100, "kg"),
        new("press", Silver, "Nad hlavou", "Tlak veľkej činky nad hlavu v sede aspoň 40 kg.", Metric.Press, 40, "kg"),
        new("pull1", Bronze, "Nad hrazdou", "Zvládni zhyb nadhmatom s vlastnou váhou.", Metric.Pullups, 1),
        new("pull10", Gold, "Desať zhybov", "Zvládni 10 zhybov nadhmatom v jednej sérii bez dopomoci.", Metric.Pullups, 10),
        new("explore", Bronze, "Objaviteľ", "Vyskúšaj spolu 10 rôznych cvikov.", Metric.Variety, 10),
        new("explore25", Silver, "Široký repertoár", "Vyskúšaj spolu 25 rôznych cvikov.", Metric.Variety, 25),
        new("explore50", Silver, "Päťdesiat spôsobov", "Vyskúšaj spolu 50 rôznych cvikov.", Metric.Variety, 50),
        new("legs", Bronze, "Deň nôh", "V jednom tréningu precvič nohy 3 rôznymi cvikmi.", Metric.Legs, 3),
        new("balance", Silver, "Celé telo", "V jednom týždni precvič hrudník, chrbát, ramená, ruky, brucho a nohy.", Metric.Balance, 6),
        new("mix", Bronze, "Dve disciplíny", "V jednom tréningu spoj silový cvik s kardiom.", Metric.Mixed, 1),
        new("plans", Bronze, "Podľa plánu", "Dokonči tréning spustený z plánu.", Metric.Planned, 1),
        new("cardio10", Bronze, "Prvých desať minút", "Zaznamenaj 10 minút kardia v tréningu.", Metric.Minutes, 10, "min"),
        new("cardio30", Silver, "Polhodina", "Zaznamenaj 30 minút kardia v tréningu.", Metric.Minutes, 30, "min"),
        new("cardio60", Silver, "Vytrvalosť", "Zaznamenaj 60 minút kardia v tréningu.", Metric.Minutes, 60, "min"),
        new("km5", Bronze, "Päť kilometrov", "Prejdi, zabehni alebo odjazdi 5 km kardia v tréningu.", Metric.Kilometers, 5, "km"),
        new("km50", Silver, "Na cestách", "Nazbieraj 50 km kardia.", Metric.AllKilometers, 50, "km"),
        new("km250", Gold, "Dlhá trať", "Nazbieraj 250 km kardia.", Metric.AllKilometers, 250, "km"),
        new("platinum", Platinum, "Legenda MyGym", "Získaj všetkých 49 ostatných trofejí.", Metric.Unlocked, 49)
    ];

    public static ProfileProgress Calculate(IEnumerable<Workout> history, IReadOnlyDictionary<Guid, Exercise> catalog, DateOnly today)
    {
        var values = new decimal[Enum.GetValues<Metric>().Length];
        var awards = new Dictionary<string, Workout>();
        var variety = new HashSet<Guid>();
        var muscleLog = Groups.ToDictionary(group => group, _ => new List<(DateOnly Day, Guid Id, string Name, int Sets)>());
        var skipped = new Dictionary<string, int>();
        var platinum = Goals.Single(g => g.Grade == Platinum);
        var days = new HashSet<DateOnly>();
        var weeklyGroups = new HashSet<string>();
        int? previousWeek = null;
        int streak = 0;
        var cutoff = today.AddMonths(-3);
        void Max(Metric metric, decimal value) => values[(int)metric] = Math.Max(values[(int)metric], value);

        foreach (var workout in history.Where(w => w.PerformedOn <= today)
                     .OrderBy(w => w.PerformedOn).ThenBy(w => w.StartedAt).ThenBy(w => w.Id))
        {
            var day = workout.PerformedOn;
            if (today.DayNumber - day.DayNumber < 28)
                foreach (var item in workout.Items.Where(i => i.Skipped))
                {
                    if (!catalog.TryGetValue(item.Option.ExerciseId, out var exercise)) continue;
                    var row = CatalogFilterRow.From(exercise, []);
                    if (!row.Cardio) skipped[row.Group] = skipped.GetValueOrDefault(row.Group) + 1;
                }
            var sets = workout.Sets.Where(s => s.Input.Kind != SetKind.Warmup).ToArray();
            if (sets.Length == 0) continue;
            var week = day.DayNumber / 7; // Deň 0 je pondelok.
            if (previousWeek != week)
            {
                streak = previousWeek + 1 == week ? streak + 1 : 1;
                previousWeek = week;
                days.Clear();
                weeklyGroups.Clear();
            }
            days.Add(day);
            int legs = 0;
            var exercises = sets.GroupBy(s => s.Option.ExerciseId).ToArray();
            foreach (var exercise in exercises)
            {
                variety.Add(exercise.Key);
                if (!catalog.TryGetValue(exercise.Key, out var item)) continue;
                var row = CatalogFilterRow.From(item, []);
                if (!row.Cardio && muscleLog.TryGetValue(row.Group, out var log))
                {
                    log.Add((day, item.Id, item.Name, exercise.Count()));
                    if (row.Group != "Krk") weeklyGroups.Add(row.Group);
                    if (row.Group == "Nohy") legs++;
                }
                if (item.OwnerId is not null) continue;
                foreach (var set in exercise)
                {
                    if (item.SourceId == "0652" && set.Option.Scheme == MeasurementScheme.Bodyweight &&
                        set.Input.Values.Load is null or 0)
                        Max(Metric.Pullups, set.Input.Values.Reps ?? 0);
                    if (set.Option is not { Unit: LoadUnit.Kg, Scheme: MeasurementScheme.ExternalLoad }) continue;
                    var kg = Metrics.Parts(set).Max(p => p.Reps > 0 ? (p.Load ?? 0) / 1000m : 0);
                    switch (item.SourceId)
                    {
                        case "0025": Max(Metric.Bench, kg); break;
                        case "0043": Max(Metric.Squat, kg); break;
                        case "0032": Max(Metric.Deadlift, kg); break;
                        case "0091": Max(Metric.Press, kg); break;
                    }
                }
            }

            var reps = sets.SelectMany(Metrics.Parts).Sum(p => (long)(p.Reps ?? 0));
            var volume = sets.Sum(s => Metrics.ExternalVolume(s) ?? 0);
            var cardio = sets.Where(s => s.Option.Scheme == MeasurementScheme.Cardio).ToArray();
            var km = cardio.SelectMany(Metrics.Parts).Sum(p => p.DistanceMeters ?? 0) / 1000m;
            values[(int)Metric.Sessions]++;
            values[(int)Metric.AllSets] += sets.Length;
            values[(int)Metric.AllVolume] += volume;
            values[(int)Metric.AllReps] += reps;
            values[(int)Metric.AllKilometers] += km;
            Max(Metric.WeekDays, days.Count);
            Max(Metric.Streak, streak);
            Max(Metric.Balance, weeklyGroups.Count);
            Max(Metric.Sets, sets.Length);
            Max(Metric.Exercises, exercises.Length);
            Max(Metric.Reps, reps);
            Max(Metric.Volume, volume);
            Max(Metric.Variety, variety.Count);
            Max(Metric.Legs, legs);
            Max(Metric.Kilometers, km);
            Max(Metric.Minutes, cardio.SelectMany(Metrics.Parts).Sum(p => p.DurationMs ?? 0) / 60000m);
            if (cardio.Length > 0 && cardio.Length < sets.Length) Max(Metric.Mixed, 1);
            if (workout.SourceVersionId.HasValue) Max(Metric.Planned, 1);
            foreach (var goal in Goals)
                if (goal.Grade != Platinum && values[(int)goal.Metric] >= goal.Target)
                    awards.TryAdd(goal.Id, workout);
            var earned = Math.Min(awards.Count, platinum.Target);
            values[(int)Metric.Unlocked] = earned;
            if (earned == platinum.Target) awards.TryAdd(platinum.Id, workout);
        }

        var sessions = (int)values[(int)Metric.Sessions];
        var muscles = Groups.Select(group =>
        {
            var log = muscleLog[group];
            var recent = log.Where(x => x.Day > cutoff).ToArray();
            var weeks = recent.Select(x => (today.DayNumber - x.Day.DayNumber) / 7).Where(w => w < 4).Distinct().Count();
            var omissions = skipped.GetValueOrDefault(group);
            var state = sessions == 0 ? TrainingFrequency.NoHistory : recent.Length == 0 ? TrainingFrequency.Inactive :
                weeks >= 3 && omissions == 0 ? TrainingFrequency.Regular : TrainingFrequency.Occasional;
            return new MuscleActivity(group, recent.Length, recent.Sum(x => x.Sets), weeks,
                log.Count == 0 ? null : log[^1].Day, state,
                recent.GroupBy(x => x.Id).Select(g => $"{g.First().Name} · {g.Count()}×").ToArray(), omissions);
        }).ToArray();
        return new(today, sessions, muscles, Goals.Select(goal =>
        {
            var first = awards.GetValueOrDefault(goal.Id);
            return new Trophy(goal.Id, goal.Grade, goal.Title, goal.Description, values[(int)goal.Metric],
                goal.Target, goal.Unit, first?.PerformedOn, first?.Id);
        }).ToArray());
    }
}
