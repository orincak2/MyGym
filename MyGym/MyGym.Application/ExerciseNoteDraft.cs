using System.Globalization;
using MyGym.Core;

namespace MyGym.Application;

/// <summary>Shortcuts edit a single plain-text note, shared with older plan documents and the notes API.</summary>
public sealed class ExerciseNoteDraft
{
    private static readonly IReadOnlyList<string> Strength = Array.AsReadOnly<string>(
        ["Sedadlo", "Opierka", "Rúčky", "Úchop", "Výška", "Sklon", "Doraz"]);
    private static readonly IReadOnlyList<string> Cardio = Array.AsReadOnly<string>(
        ["Sklon", "Rýchlosť", "Odpor", "Sedadlo", "Riadidlá", "Tempo"]);

    private readonly List<(string Name, string Value)> settings = [];
    private string freeText;
    public string FreeText
    {
        get => freeText;
        set
        {
            freeText = value.Trim();
            Text = Compose(settings);
        }
    }

    public string OtherSettings(IEnumerable<string> visible) =>
        Sentence(settings.Where(entry => !visible.Contains(entry.Name)).ToList());

    private string Compose(List<(string Name, string Value)> entries)
    {
        var line = Sentence(entries);
        return freeText.Length == 0 ? line : line.Length == 0 ? freeText : line + "\n" + freeText;
    }
    public IReadOnlyList<string> Shortcuts { get; }
    public string Text { get; private set; }

    public ExerciseNoteDraft(string? text, MeasurementScheme scheme)
    {
        Shortcuts = scheme == MeasurementScheme.Cardio ? Cardio : Strength;
        freeText = Text = text ?? "";

        // Recognize only a complete first line in our own format. Never consume a partial
        // match in a manually written sentence, or split a decimal such as 4,5.
        var end = Text.IndexOf('\n');
        var first = (end < 0 ? Text : Text[..end]).TrimEnd('\r');
        if (!first.EndsWith('.')) return;
        var parsed = new List<(string Name, string Value)>();
        foreach (var part in first[..^1].Split(", ", StringSplitOptions.None))
        {
            var name = Shortcuts.FirstOrDefault(x => part.StartsWith(x + " ", StringComparison.OrdinalIgnoreCase));
            if (name is null || parsed.Any(x => x.Name == name)) return;
            var value = part[(name.Length + 1)..].Trim();
            if (value.Length == 0) return;
            parsed.Add((name, value));
        }
        if (Sentence(parsed) != first) return;
        settings = parsed;
        freeText = end < 0 ? "" : Text[(end + 1)..];
    }

    public string Value(string name) => settings.Find(x => x.Name == name).Value ?? "";

    // Keep older text settings intact. A word (e.g. "široké") can still be changed
    // in the note, but a tap on + or − must never silently replace it with a number.
    private bool NextValue(string name, int direction, out decimal next)
    {
        next = 0;
        var value = Value(name);
        if (direction is not (1 or -1)) return false;
        if (value.Length == 0) { next = 1; return direction == 1; }
        if (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var n) || (direction > 0 && n > decimal.MaxValue - 1))
            return false;
        next = n + direction;
        return true;
    }

    public bool CanStep(string name, int direction) => NextValue(name, direction, out _);

    public bool TryStep(string name, int direction, int limit = int.MaxValue)
    {
        if (!NextValue(name, direction, out var next)) return false;
        return TrySet(name, next <= 0 ? "" : next.ToString(CultureInfo.InvariantCulture).Replace('.', ','), limit);
    }

    public bool TrySet(string name, string? value, int limit = int.MaxValue)
    {
        if (!Shortcuts.Contains(name)) throw new ArgumentOutOfRangeException(nameof(name));
        var input = value?.Trim() ?? "";
        if (input == Value(name)) return true;
        var next = settings.ToList();
        var i = next.FindIndex(x => x.Name == name);
        if (input.Length == 0) next.RemoveAt(i);
        else if (i < 0) next.Add((name, input));
        else next[i] = (name, input);

        var text = Compose(next);
        if (text.Length > limit) return false;
        settings.Clear();
        settings.AddRange(next);
        Text = text;
        return true;
    }

    private static string Sentence(List<(string Name, string Value)> entries) =>
        entries.Count == 0 ? "" : string.Join(", ", entries.Select((pair, index) =>
            $"{(index == 0 ? pair.Name : pair.Name.ToLowerInvariant())} {pair.Value}")) + ".";
}
