using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private View ExerciseHistory(FeaturePage page, Exercise exercise, Workout[] workoutsForExercise,
        Guid? filter, Action<Guid?> select)
    {
        var all = ExerciseResult.History(workoutsForExercise, exercise.Id);
        if (all.Length == 0) return EmptyExerciseHistory();
        var machines = all.DistinctBy(r => r.Option.OptionId).ToArray();
        var selected = machines.FirstOrDefault(r => r.Option.OptionId == filter);
        var visible = selected is null ? all : all.Where(r => r.Option.OptionId == filter).ToArray();
        var list = new VerticalStackLayout { Spacing = 11 };
        if (machines.Length > 1 || machines[0].Option.Equipment.Length > 0)
        {
            var n = visible.DistinctBy(r => r.Workout.Id).Count();
            var count = n switch { 1 => "1 tréning", >= 2 and <= 4 => $"{n} tréningy", _ => $"{n} tréningov" };
            var filterRow = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(17)],
                ColumnSpacing = 8, Padding = new Thickness(15, 5) };
            var title = Ui.Label(selected is null ? "Všetky stroje" : OptionName(selected.Option), 16, true);
            var total = Ui.Label(count, 13, muted: true);
            title.VerticalOptions = total.VerticalOptions = LayoutOptions.Center;
            filterRow.Add(title);
            filterRow.Add(total, 1);
            filterRow.Add(Ui.Icon("Down", 11, "Muted"), 2);
            list.Add(UI.Tap(Ui.Card(filterRow, 0, outlined: false), $"{title.Text}, {count}", Pick));
        }

        // Limit the number of native views without limiting the data used for records.
        var offset = 0;
        Button more = null!;
        more = UI.TextButton("LoadMore", Next, "PlanLink");
        _ = Next();
        return list;

        Task Next()
        {
            list.Remove(more);
            var last = Math.Min(visible.Length, offset + 24);
            for (; offset < last; offset++)
            {
                var item = visible[offset];
                var date = item.Workout.PerformedOn;
                var prev = offset == 0 ? default : visible[offset - 1].Workout.PerformedOn;
                if (offset == 0 || date.Month != prev.Month || date.Year != prev.Year)
                {
                    var month = Texts.Slovak.DateTimeFormat.GetMonthName(date.Month);
                    var heading = Ui.Label($"{char.ToUpper(month[0], Texts.Slovak)}{month[1..]} {date.Year}", 17, true);
                    heading.Margin = new Thickness(1, 4, 0, 0);
                    list.Add(heading);
                }
                var day = Ui.Label(date.Day.ToString(), 16, true);
                var abbr = Ui.Label(Texts.Slovak.DateTimeFormat.GetAbbreviatedMonthName(date.Month).TrimEnd('.'), 12, muted: true);
                day.HorizontalTextAlignment = abbr.HorizontalTextAlignment = TextAlignment.Center;
                var stamp = Ui.Stack(day, abbr);
                stamp.Spacing = -1;
                stamp.VerticalOptions = LayoutOptions.Center;
                var badge = FilterTile(stamp, "Raised", 12);
                badge.MinimumHeightRequest = 46;
                var record = ShortSet(item.BestSet);
                var machine = $"{OptionName(item.Option)} · {item.Workout.GymName}";
                var text = Ui.Stack(Ui.Label(record, 16, true), Ui.Label(machine, 13, muted: true));
                text.Spacing = 1;
                text.VerticalOptions = LayoutOptions.Center;
                var row = new Grid { ColumnDefinitions = [new(43), new(GridLength.Star), new(16)], ColumnSpacing = 10 };
                row.Add(badge);
                row.Add(text, 1);
                row.Add(Ui.Icon("Next", 12, "Muted"), 2);
                list.Add(UI.Tap(Ui.Card(row, 13, outlined: false), $"{date:d.M.yyyy}, {record}, {machine}",
                    () => PushAsync(WorkoutDetailPage(item.Workout.Id, item.Option.OptionId, false))));
            }
            if (offset < visible.Length) list.Add(more);
            return Task.CompletedTask;
        }

        Task Pick()
        {
            var options = new VerticalStackLayout { Spacing = 8 };
            Add("Všetky stroje", null);
            foreach (var record in machines)
                Add($"{OptionName(record.Option)} · {record.Workout.GymName}", record.Option.OptionId);
            page.ShowSheet(Ui.Label("Vybavenie", 20, true), options, style: SheetStyle.PlanActions);
            return Task.CompletedTask;

            void Add(string name, Guid? id)
            {
                var choice = UI.TextButton(name, () =>
                {
                    page.DismissSheet(false);
                    select(id);
                    return Task.CompletedTask;
                }, selected?.Option.OptionId == id ? "PlanLink" : "Text");
                options.Add(FilterTile(choice, "Raised"));
            }
        }
    }

    private static View EmptyExerciseHistory() => Ui.Card(Ui.Label("NoHistory", 15, muted: true), outlined: false);

    private static string ShortSet(PerformedSet set)
    {
        var v = set.Input.Values;
        if (v.DurationMs is { } time)
            return Duration(time) + (v.DistanceMeters is { } m ? $" · {Number(m / 1000m)} km" : "");
        if (v.Load is { } load)
            return (set.Option.Unit == LoadUnit.Level ? $"Stupeň {load}" : $"{Number(load / 1000m)} kg")
                + (v.Reps is { } reps ? $" × {reps}" : "");
        if (v.AssistanceGrams is { } grams) return $"−{Number(grams / 1000m)} kg × {v.Reps}";
        return v.Reps is { } n ? $"{n} opak." : SetLabel(set);
    }

    private View ExerciseProgress(Guid owner, Exercise exercise, ExecutionOption? linked, Workout[] history)
    {
        var records = ExerciseResult.History(history, exercise.Id, linked?.Id);
        if (records.Length == 0) return EmptyExerciseHistory();
        var option = records[0].Option;
        var sides = records.Where(r => r.Option.OptionId == option.OptionId).SelectMany(r => r.Sets)
            .Where(s => s.Input.Kind != SetKind.Warmup).Select(s => s.Input.Side).Distinct().Order().ToArray();
        if (sides.Length == 0) return EmptyExerciseHistory();
        var side = sides[0];
        var preference = $"mygym.progress.weight.{owner:N}";
        var useWeight = Preferences.Default.Get(preference, false);
        var host = new ContentView();
        var stack = new VerticalStackLayout { Spacing = 10 };
        if (linked is null && option.Equipment.Length > 0)
            stack.Add(Ui.Label($"{OptionName(option)} · {records[0].Workout.GymName}", 14, muted: true));
        if (sides.Length > 1)
        {
            var picker = Ui.Picker("Side", sides, s => Texts.Get(s.ToString()), 0);
            picker.SelectedIndexChanged += (_, _) =>
            {
                if (picker.SelectedIndex < 0) return;
                side = sides[picker.SelectedIndex];
                Render();
            };
            stack.Add(picker);
        }
        stack.Add(host);
        Render();
        return stack;

        void Render()
        {
            var points = ExerciseResult.Progress(records, option.OptionId, side);
            if (points.Length == 0) { host.Content = EmptyExerciseHistory(); return; }
            var kg = option.Scheme == MeasurementScheme.ExternalLoad && option.Unit == LoadUnit.Kg;
            var timed = option.Scheme is MeasurementScheme.Cardio or MeasurementScheme.Duration;
            var levels = option.Unit == LoadUnit.Level;
            var label = kg ? useWeight ? "Najvyššia váha" : "Objem za tréning" :
                timed ? "Čas za tréning" : levels ? "Najvyšší stupeň" : "Počet opakovaní";
            var unit = kg ? "kg" : timed ? "min" : levels ? "" : "opak.";
            decimal Value(ProgressPoint p) => kg ? (useWeight ? p.MaxKg : p.VolumeKg) ?? 0 :
                timed ? Math.Round(p.DurationMs / 60000m, 2) : levels ? p.MaxLevel ?? 0 : p.Reps;
            string Result(ProgressPoint p) => timed ? Duration(p.DurationMs) : $"{Number(Value(p))} {unit}".Trim();
            var latest = points[^1];
            var best = points.Reverse().MaxBy(Value)!;
            var stats = Ui.Row(Stat("Clock", "Naposledy", latest), Stat("Trophy", "Rekord", best));
            var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
            header.Add(Ui.Label(label, 17, true));
            header.Add(Ui.Label(unit, 14, muted: true), 1);
            var recent = points.TakeLast(5).ToArray();
            var graph = new ExerciseGraph(recent.Select(Value).ToArray(),
                recent.Select(p => p.Date.ToString("d.M.", Texts.Slovak)).ToArray());
            SemanticProperties.SetDescription(graph, label + ", " + string.Join(", ", recent.Select(p =>
                $"{p.Date:d.M.yyyy} {Result(p)}")));
            var chart = Ui.Stack(header, graph);
            chart.Spacing = 9;
            if (kg)
            {
                chart.Add(Ui.Row(Metric(false, "Objem"), Metric(true, "Váha")));
                Button Metric(bool weight, string name)
                {
                    var selected = useWeight == weight;
                    var button = UI.TextButton((selected ? "✓  " : "") + name, () =>
                    {
                        useWeight = weight;
                        Preferences.Default.Set(preference, weight);
                        Render();
                        return Task.CompletedTask;
                    });
                    button.SetDynamicResource(VisualElement.BackgroundColorProperty, selected ? "ExerciseTint" : "Raised");
                    button.SetDynamicResource(Button.FontFamilyProperty, "FontBody");
                    button.RemoveDynamicResource(Button.CornerRadiusProperty);
                    button.CornerRadius = 23;
                    button.MinimumHeightRequest = 44;
                    return button;
                }
            }

            var last = records.First(r => r.Workout.Id == latest.WorkoutId && r.Option.OptionId == option.OptionId);
            var performed = last.Sets.Where(s => s.Input.Side == side && s.Input.Kind != SetKind.Warmup).ToArray();
            var summary = new Grid { ColumnDefinitions = [new(17), new(GridLength.Star), new(14)], ColumnSpacing = 8 };
            summary.Add(Ui.Icon("List", 15, "PlanLink"));
            summary.Add(Ui.Label("Posledné série", 17, true), 1);
            summary.Add(Ui.Icon("Next", 11, "Muted"), 2);
            var preview = Ui.Stack(summary);
            preview.Spacing = 8;
            foreach (var chunk in performed.Take(6).Chunk(3))
                preview.Add(Ui.Row(chunk.Select(s =>
                {
                    if (!kg || s.Input.Values.Load is not int grams)
                        return (View)Ui.Label(ShortSet(s), 14, true);
                    var values = Ui.Stack(Ui.Label($"{Number(grams / 1000m)} kg", 15, true),
                        Ui.Label($"{s.Input.Values.Reps} opak.", 13, muted: true));
                    values.Spacing = 0;
                    return values;
                }).ToArray()));
            if (performed.Length > 6) preview.Add(Ui.Label($"+ {performed.Length - 6}", 13, muted: true));
            var card = UI.Tap(Ui.Card(preview, 14, outlined: false),
                "Posledné série · " + string.Join(", ", performed.Select(ShortSet)),
                () => PushAsync(WorkoutDetailPage(last.Workout.Id, option.OptionId, false)));
            var block = Ui.Stack(stats, Ui.Card(chart, 14, outlined: false), card);
            block.Spacing = 11;
            host.Content = block;

            View Stat(string icon, string title, ProgressPoint point)
            {
                var text = new HorizontalStackLayout { Spacing = 7, Children =
                    { Ui.Icon(icon, 14, "PlanLink"), Ui.Label(title, 13, muted: true) } };
                var info = Ui.Stack(text, Ui.Label(Result(point), 20, true),
                    Ui.Label(point.Date.ToString("d. M.", Texts.Slovak), 13, muted: true));
                info.Spacing = 2;
                return Ui.Card(info, 13, outlined: false);
            }
        }
    }
}
