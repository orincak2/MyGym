using MyGym.Core;

namespace MyGym.Application;

public sealed record MuscleTarget(string Group, string? Focus, string Name, bool Back);

public static class ExerciseGuide
{
    // Keep selection, including an explicit disconnect, private to this account and gym.
    public static ExecutionOption? Select(ExecutionOption[] available, Guid? preferred, Guid? saved)
    {
        if (preferred is not null && available.FirstOrDefault(x => x.Id == preferred) is { } item)
            return item;
        if (saved == Guid.Empty) return null;
        return available.FirstOrDefault(x => x.Id == saved) ?? available.FirstOrDefault();
    }

    public static string[] Settings(Exercise exercise, ExecutionOption? option)
    {
        if (option is not { Components.Length: > 0 }) return [];
        if (exercise.Scheme == MeasurementScheme.Cardio)
            return exercise.TargetGroup switch
            {
                "Beh" or "Chôdza" when exercise.SourceId is "0684" or "3666" => ["Sklon", "Rýchlosť"],
                "Bicykel" => ["Sedadlo", "Odpor"],
                "Schody" or "Chôdza" => ["Odpor", "Tempo"],
                _ => []
            };
        if (exercise.SourceId is "0739" or "1425" or "2287" or "2611" or "1391" or "1392")
            return ["Opierka", "Doraz"];
        if (option.Components.Any(x => x.ImageKey == "incline")) return ["Sklon", "Sedadlo"];
        return exercise.SourceEquipment switch
        {
            "leverage machine" or "sled machine" or "assisted" => ["Sedadlo", "Opierka"],
            "smith machine" => ["Výška", "Doraz"],
            "cable" => ["Výška", "Úchop"],
            _ => []
        };
    }

    public static string Subtitle(Exercise exercise)
    {
        if (exercise.Scheme == MeasurementScheme.Cardio && exercise.TargetGroup is { } activity)
            return $"Kardio · {activity}";
        var target = Muscles(exercise).FirstOrDefault();
        if (target is null || target.Name == target.Group) return exercise.Muscle;
        var name = target.Focus switch
        {
            "Predné stehná" => "Predná strana stehien",
            "Zadné stehná" => "Zadná strana stehien",
            _ => target.Name
        };
        return $"{target.Group} · {name}";
    }

    // Cardio uses activity and equipment as facets. Those are not anatomical regions.
    public static MuscleTarget[] Muscles(Exercise exercise)
    {
        if (exercise.OwnerId.HasValue || exercise.Focus is not { Length: > 0 } focus || exercise.TargetGroup is not { } group)
            return [];
        if (exercise.Scheme == MeasurementScheme.Cardio)
        {
            var legs = new MuscleTarget("Nohy", "Predné stehná", "Predné stehná", false);
            var calves = new MuscleTarget("Nohy", "Lýtka", "Lýtka", true);
            var glutes = new MuscleTarget("Nohy", "Zadok", "Sedacie svaly", true);
            var core = new MuscleTarget("Brucho", "Stred", "Stred tela", false);
            var arms = new MuscleTarget("Ramená", null, "Ramená", false);
            return exercise.SourceId switch
            {
                "0630" or "3360" => [core, arms, legs],
                "1160" or "0501" or "1201" => [legs, core, arms],
                "2612" or "3224" or "3219" or "3223" => [calves, legs],
                "3636" => [core, legs],
                "2138" or "0798" or "2141" or "2311" or "3361" or "3666" => [legs, glutes],
                _ => [legs, calves, glutes]
            };
        }
        return focus.Select(part => new MuscleTarget(group, part, DisplayName(group, part),
            group == "Chrbát" || part is "Triceps" or "Zadné" or "Zadok" or "Zadné stehná" or "Lýtka")).ToArray();
    }

    private static string DisplayName(string group, string part) => (group, part) switch
    {
        ("Nohy", "Zadok") => "Sedacie svaly",
        ("Hrudník", "Stred") => "Stred hrudníka",
        ("Ramená", "Predné") => "Predné ramená",
        ("Ramená", "Bočné") => "Bočné ramená",
        ("Ramená", "Zadné") => "Zadné ramená",
        ("Chrbát", "Šírka") => "Široký sval chrbta",
        ("Chrbát", "Stred") => "Stred chrbta",
        ("Brucho", "Horné") => "Horná časť brucha",
        ("Brucho", "Dolné") => "Dolná časť brucha",
        ("Brucho", "Stred") => "Stred brucha",
        ("Brucho", "Bočné") => "Šikmé brušné svaly",
        ("Krk", _) => "Bočná strana krku",
        _ => part
    };
}
