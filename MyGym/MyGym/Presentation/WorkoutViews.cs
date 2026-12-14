using System.Globalization;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private async Task StartWorkoutAsync(Guid owner, string name, Plan? plan = null, Guid? day = null,
        DateOnly? date = null, IReadOnlyDictionary<Guid, Guid>? alternatives = null)
    {
        var draft = await runtime.StartAsync(owner, Gym, name, plan, day, date, alternatives);
        await OpenWorkoutAsync(draft);
    }

    private FeaturePage ChangeExecutionPage(WorkoutItem item, Func<OptionSnapshot, Task> callback) =>
        Page("ChangeExecution", async ct =>
        {
            var details = await catalog.GetExerciseAsync(Gym.Id, item.Option.ExerciseId, ct);
            var suggestions = await catalog.GetAlternativesAsync(Gym.Id, item.Option.ExerciseId, item.Option.OptionId, ct);
            var choices = new List<OptionSnapshot>();
            if (item.OriginalExerciseId != item.Option.ExerciseId)
            {
                var original = await catalog.GetExerciseAsync(Gym.Id, item.OriginalExerciseId, ct);
                choices.AddRange(original.Options.Where(option => option.Availability == Availability.Available)
                    .Select(Rules.Snapshot));
            }
            foreach (var alternate in item.Alternatives)
            {
                var candidate = await catalog.GetExerciseAsync(Gym.Id, alternate.Option.ExerciseId, ct);
                if (candidate.Options.Any(option => option.Id == alternate.Option.OptionId && option.Availability == Availability.Available))
                    choices.Add(alternate.Option);
            }
            var stack = Ui.Stack(Ui.Label(item.Option.Name, 26, true), Ui.Label("ChooseEquipment", 18, true));
            foreach (var option in details.Options.Where(option => option.Availability == Availability.Available &&
                option.Id != item.Option.OptionId))
                stack.Add(Choice(Rules.Snapshot(option), false));
            choices.AddRange(suggestions.Select(Rules.Snapshot));
            var alternatives = choices.DistinctBy(choice => choice.OptionId).Take(2).ToArray();
            if (alternatives.Length > 0)
                stack.Add(Ui.Label("Alternatives", 20, true));
            foreach (var option in alternatives)
                stack.Add(Choice(option, true));
            return stack;

            View Choice(OptionSnapshot option, bool includeName) => Ui.Card(UI.Button(
                includeName ? $"{option.Name}\n{OptionName(option)}" : OptionName(option), async () =>
                {
                    await BackAsync();
                    await callback(option);
                }));
        });

    private FeaturePage RecordedSetPage(PerformedSet set, Func<SetInput, Task> save, Func<Task>? remove,
        Func<string, SetInput, Task>? revise = null) => StaticPage("EditSet", () =>
    {
        var fields = SetFields.Create(set.Option, set.Input, UI);
        var reason = Ui.Entry("Reason");
        var stack = Ui.Stack(Ui.Label(set.Option.Name, 25, true),
            Ui.Label(OptionName(set.Option), muted: true), fields.View);
        if (revise is not null)
            stack.Add(reason);
        stack.Add(UI.Button("Save", async () =>
        {
            var input = fields.Value();
            Rules.ValidateSet(set.Option, input);
            if (revise is not null)
                await revise(reason.Text ?? "", input);
            else
                await save(input);
            await BackAsync();
        }, true));
        if (remove is not null)
            stack.Add(UI.Button("RemoveSet", async () =>
            {
                if (!await UI.ConfirmAsync("RemoveSet", "RemoveSetQuestion")) return;
                await remove();
                await BackAsync();
            }));
        return stack;
    });

    private static string NextTarget(WorkoutDraft draft)
    {
        var previous = draft.Sets.LastOrDefault();
        var current = draft.Items.FirstOrDefault(item => item.Id == previous?.ItemId);
        var target = current?.Targets.ElementAtOrDefault(previous?.Ordinal ?? 0);
        return target is not null && current is not null
            ? $"{current.Option.Name} · {TargetLabel(target, current.Option)}"
            : draft.Items.SkipWhile(item => item.Id != current?.Id).Skip(1)
                .FirstOrDefault(item => !item.Skipped)?.Option.Name ?? Texts.Get("NextSet");
    }

    private static string Duration(double milliseconds) =>
        TimeSpan.FromMilliseconds(Math.Clamp(milliseconds, 0, TimeSpan.FromDays(365).TotalMilliseconds))
            .ToString(milliseconds >= 3_600_000 ? @"hh\:mm\:ss" : @"mm\:ss", CultureInfo.InvariantCulture);

    private static int ParseInt(string value) => int.TryParse(value, NumberStyles.Integer, Texts.Slovak, out var result) ? result :
        throw new GymException(ErrorCode.Validation, "InvalidNumber");

    private static decimal? ParseNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (decimal.TryParse(value.Trim().Replace('.', ','), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            Texts.Slovak, out var result)) return result;
        throw new GymException(ErrorCode.Validation, "InvalidNumber");
    }

    private static string Number(decimal? value) => value?.ToString("0.###", Texts.Slovak) ?? "";

    private static string SetLabel(PerformedSet set)
    {
        var value = set.Input.Values;
        var load = value.Load.HasValue ? (set.Option.Unit == LoadUnit.Level
            ? $"{value.Load} {Texts.Get("UnitLevel")}" : $"{Number(value.Load / 1000m)} kg") : null;
        var metrics = new[] { load, value.AssistanceGrams.HasValue ? $"−{Number(value.AssistanceGrams / 1000m)} kg" : null,
            value.Reps.HasValue ? $"{value.Reps} {Texts.Get("Reps")}" : null,
            value.DurationMs.HasValue ? Duration(value.DurationMs.Value) : null,
            value.DistanceMeters.HasValue ? $"{Number(value.DistanceMeters / 1000m)} km" : null };
        var result = $"{set.Ordinal}. {Texts.Get(set.Input.Kind.ToString())} · {string.Join(" · ", metrics.OfType<string>())}";
        if (set.Input.DropParts is { Length: > 0 } parts) result += $" · {parts.Length + 1} {Texts.Get("Parts")}";
        if (set.Input.RpeHalfPoints is { } rpe) result += $" · RPE {Number(rpe / 2m)}";
        return result;
    }

    private static string TargetLabel(SetTarget target, OptionSnapshot option)
    {
        static string? Value(Target? value, string unit) => value is null ? null :
            (value.Exact is { } exact ? Number(exact) : $"{Number(value.Min)}–{Number(value.Max)}") + " " + unit;
        return string.Join(" · ", new[] { Value(target.Load, option.Unit == LoadUnit.Level ? Texts.Get("UnitLevel") : "kg"),
            Value(target.Reps, Texts.Get("Reps")), Value(target.Assistance, Texts.Get("Assistance")),
            Value(target.Seconds, "s"), Value(target.Kilometers, "km") }.OfType<string>());
    }

    private sealed class SetFields
    {
        public event EventHandler? Changed;
        public View View { get; }
        public View? Options { get; private set; }
        private readonly Func<SetInput> _read;
        private SetFields(View view, Func<SetInput> read) { View = view; _read = read; }
        public SetInput Value() => _read();

        public static SetFields Create(OptionSnapshot option, SetInput input, Ui ui, bool allowDistance = true, bool showOptions = true)
        {
            var content = Ui.Stack();
            var inputs = new List<Entry>();
            var fields = MeasurementInputs(input.Values);
            content.Add(fields.Layout);
            var kind = Ui.Picker("SetType", Enum.GetValues<SetKind>(), value => Texts.Get(value.ToString()), (int)input.Kind);
            var side = Ui.Picker("Side", Enum.GetValues<Side>(), value => Texts.Get(value.ToString()), (int)input.Side);
            var rpe = Ui.Entry("RPE", Number(input.RpeHalfPoints / 2m), Keyboard.Numeric);
            var note = Ui.Editor("SetNote", input.Note);
            var advanced = Ui.Stack(Ui.Row(kind, side), rpe, note);
            var parts = new List<(View Layout, Func<Measurements> Read)>();
            var drop = Ui.Stack();
            foreach (var part in input.DropParts ?? []) AddPart(part);
            drop.Add(ui.Button("AddDropPart", () =>
            {
                AddPart(new());
                return Task.CompletedTask;
            }));
            drop.IsVisible = input.Kind == SetKind.Drop;
            advanced.Add(drop);
            advanced.IsVisible = input.Kind != SetKind.Work || input.RpeHalfPoints.HasValue || !string.IsNullOrEmpty(input.Note);
            if (showOptions)
            {
                content.Add(ui.TextButton("SetOptions", () => { advanced.IsVisible = !advanced.IsVisible; return Task.CompletedTask; }));
                content.Add(advanced);
            }
            var model = new SetFields(content, () =>
            {
                var score = ParseNumber(rpe.Text) * 2;
                Rules.Require(score is null || decimal.Truncate(score.Value) == score, ErrorCode.Validation, "InvalidRpe");
                return new(fields.Read(), (SetKind)kind.SelectedIndex, (Side)side.SelectedIndex, (int?)score,
                    string.IsNullOrWhiteSpace(note.Text) ? null : note.Text.Trim(),
                    kind.SelectedIndex == (int)SetKind.Drop ? parts.Select(p => p.Read()).ToArray() : null);
            });
            model.Options = advanced;
            foreach (var entry in inputs) entry.TextChanged += Trigger;
            rpe.TextChanged += Trigger;
            note.TextChanged += Trigger;
            side.SelectedIndexChanged += Trigger;
            kind.SelectedIndexChanged += (_, _) => { drop.IsVisible = kind.SelectedIndex == (int)SetKind.Drop; Trigger(null, EventArgs.Empty); };
            return model;

            void Trigger(object? sender, EventArgs e) => model.Changed?.Invoke(model, e);

            void AddPart(Measurements value)
            {
                var part = MeasurementInputs(value);
                parts.Add(part);
                drop.Insert(Math.Max(0, drop.Children.Count - 1), Ui.Card(part.Layout));
            }

            (View Layout, Func<Measurements> Read) MeasurementInputs(Measurements value)
            {
                var panel = Ui.Stack();
                var weight = Make("Weight", option.Unit == LoadUnit.Level ? value.Load : value.Load / 1000m, 2.5m);
                var reps = Make("Reps", value.Reps, 1);
                var assistance = Make("Assistance", value.AssistanceGrams / 1000m, 2.5m);
                var seconds = Make("Seconds", value.DurationMs / 1000m, 1);
                var km = Make("Kilometers", value.DistanceMeters / 1000m, .1m);
                var incline = Make("Incline", value.InclinePercent, .5m);
                var resistance = Make("Resistance", value.ResistanceLevel, 1);
                if (option.Scheme is MeasurementScheme.ExternalLoad or MeasurementScheme.Bodyweight)
                    panel.Add(weight.Row);
                if (option.Scheme is MeasurementScheme.ExternalLoad or MeasurementScheme.Bodyweight or MeasurementScheme.Assisted)
                    panel.Add(reps.Row);
                if (option.Scheme == MeasurementScheme.Assisted) panel.Add(assistance.Row);
                if (option.Scheme is MeasurementScheme.Cardio or MeasurementScheme.Duration) panel.Add(seconds.Row);
                if (option.Scheme == MeasurementScheme.Cardio)
                {
                    if (allowDistance) panel.Add(km.Row);
                    panel.Add(Ui.Row(incline.Row, resistance.Row));
                }
                return (panel, () => new((int?)Integer(reps.Entry.Text),
                    ConvertValue<int>(weight.Entry.Text, option.Unit == LoadUnit.Level ? decimal.ToInt32 : Rules.Grams),
                    ConvertValue(assistance.Entry.Text, Rules.Grams),
                    ConvertValue(seconds.Entry.Text, Rules.Milliseconds),
                    ConvertValue(km.Entry.Text, Rules.Milliseconds),
                    ParseNumber(incline.Entry.Text), ParseNumber(resistance.Entry.Text)));
            }

            (Entry Entry, View Row) Make(string label, decimal? value, decimal increment)
            {
                if (label == "Weight" && option.Unit == LoadUnit.Level) { label = "UnitLevel"; increment = 1; }
                var entry = Ui.Entry(label, Number(value), Keyboard.Numeric);
                entry.Placeholder = "–";
                entry.FontSize = 38;
                entry.MinimumHeightRequest = 58;
                entry.SetDynamicResource(Entry.FontFamilyProperty, "FontStrong");
                entry.HorizontalTextAlignment = TextAlignment.Center;
                entry.VerticalTextAlignment = TextAlignment.Center;
                inputs.Add(entry);
                var row = new Grid { ColumnDefinitions = [new(54), new(GridLength.Star), new(54)], ColumnSpacing = 10 };
                var minus = ui.OutlineButton("−", () => Adjust(-increment));
                var plus = ui.OutlineButton("+", () => Adjust(increment));
                minus.FontSize = 34; plus.FontSize = 34;
                minus.MinimumHeightRequest = 58; plus.MinimumHeightRequest = 58;
                minus.Padding = 0; plus.Padding = 0;
                SemanticProperties.SetDescription(minus, $"{Texts.Get("Decrease")} {Texts.Get(label)}");
                SemanticProperties.SetDescription(plus, $"{Texts.Get("Increase")} {Texts.Get(label)}");
                row.Add(minus, 0); row.Add(Ui.Card(entry, 0), 1); row.Add(plus, 2);
                return (entry, Ui.Card(Ui.Stack(Ui.Label(label == "Weight" ? "Váha (kg)" : label, 19, true), row), 18));

                Task Adjust(decimal diff)
                {
                    entry.Text = Number(Math.Max(0, (ParseNumber(entry.Text) ?? 0) + diff));
                    return Task.CompletedTask;
                }
            }

            static int? Integer(string? inputText)
            {
                var parsed = ParseNumber(inputText);
                Rules.Require(parsed is null || decimal.Truncate(parsed.Value) == parsed, ErrorCode.Validation, "InvalidNumber");
                return (int?)parsed;
            }
            static T? ConvertValue<T>(string? inputText, Func<decimal, T> convert) where T : struct =>
                ParseNumber(inputText) is { } v ? convert(v) : null;
        }
    }
}
