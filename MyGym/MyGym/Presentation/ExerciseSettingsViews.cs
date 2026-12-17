using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private View ExerciseSettings(FeaturePage page, Guid owner, Exercise exercise, ExecutionOption? option, string gym)
    {
        var optionId = option?.Id ?? Guid.Empty;
        var fields = ExerciseGuide.Settings(exercise, option);
        var host = new ContentView { MinimumHeightRequest = fields.Length == 0 ? 58 : 138 };
        var note = "";
        var working = false;
        host.Loaded += Initial;
        return host;

        async void Initial(object? sender, EventArgs args)
        {
            host.Loaded -= Initial;
            await Load();
        }

        async Task Load()
        {
            try
            {
                note = await workouts.GetExerciseNoteAsync(owner, exercise.Id, optionId) ?? "";
                Render();
            }
            catch (Exception error)
            {
                host.Content = Ui.Card(Ui.Stack(Ui.Label(Texts.Error(error), 14),
                    UI.TextButton("Znova načítať poznámku", Load, "PlanLink")), 12, outlined: false);
            }
        }

        void Render()
        {
            var draft = new ExerciseNoteDraft(note, exercise.Scheme);
            var contents = new VerticalStackLayout { Spacing = 5 };
            if (fields.Length != 0)
            {
                contents.Add(Ui.Label("Moje nastavenie", 16, true));
                contents.Add(SettingControls(fields, draft, async (field, direction) =>
                {
                    if (working) return;
                    var changed = new ExerciseNoteDraft(note, exercise.Scheme);
                    if (changed.TryStep(field, direction)) await Save(changed, false);
                }));
            }
            var preview = string.Join(" ", new[] { draft.OtherSettings(fields), draft.FreeText }
                .Where(s => s.Length > 0));
            var text = Ui.Label(preview.Length == 0 ? "Pridať poznámku" : "", 14);
            if (preview.Length > 0) text.Text = preview;
            text.VerticalOptions = LayoutOptions.Center;
            text.MaxLines = 2;
            text.LineBreakMode = LineBreakMode.TailTruncation;
            text.SetDynamicResource(Label.TextColorProperty, preview.Length == 0 ? "PlanLink" : "PlanEquipment");
            var row = new Grid { ColumnDefinitions = [new(16), new(GridLength.Star), new(20)], ColumnSpacing = 9 };
            row.Add(Ui.Icon("Pin", 14, "PlanLink"));
            row.Add(text, 1);
            row.Add(Ui.Icon("Pencil", 15, "PlanLink"), 2);
            contents.Add(UI.Tap(row, "Upraviť poznámku · " + text.Text, Edit));
            var card = Ui.Card(contents, 14, outlined: false);
            card.Padding = new Thickness(14, fields.Length == 0 ? 6 : 12, 14, 4);
            host.Content = card;
        }

        Task Edit()
        {
            if (working) return Task.CompletedTask;
            var draft = new ExerciseNoteDraft(note, exercise.Scheme);
            var label = option is { Components.Length: > 0 } ? $"{OptionName(option)} · {gym}" : exercise.Name;
            var stack = Ui.Stack(Ui.Label(label, 14, muted: true));
            stack.Spacing = 10;
            if (fields.Length > 0)
            {
                var controls = new ContentView();
                void Refresh() => controls.Content = SettingControls(fields, draft, (field, direction) =>
                {
                    if (draft.TryStep(field, direction)) Refresh();
                    return Task.CompletedTask;
                });
                Refresh();
                stack.Add(controls);
            }
            // Older notes can also contain a text setting (e.g. "Úchop široký.")
            // or settings outside the two shortcuts on this card.
            var extra = draft.Shortcuts.Where(name => draft.Value(name).Length > 0 &&
                (!fields.Contains(name) || !draft.CanStep(name, -1)))
                .Select(name => (Name: name, Field: Ui.Entry(name))).ToArray();
            foreach (var (name, field) in extra)
            {
                field.Text = draft.Value(name);
                SemanticProperties.SetDescription(field, name);
                stack.Add(Ui.Label(name, 14, muted: true));
                stack.Add(field);
            }
            stack.Add(Ui.Label("Poznámka", 16, true));
            var editor = Ui.Editor("Napíš vlastnú poznámku…", draft.FreeText);
            editor.BackgroundColor = Colors.Transparent;
            editor.VerticalTextAlignment = TextAlignment.Start;
            editor.FontSize = 16;
            SemanticProperties.SetDescription(editor, "Poznámka");
            var input = FilterTile(editor, "Raised");
            input.Padding = new Thickness(10, 4);
            stack.Add(input);
            var save = UI.Button("Save", async () =>
            {
                foreach (var (name, field) in extra) draft.TrySet(name, field.Text);
                draft.FreeText = editor.Text ?? "";
                await Save(draft, true);
            }, true);
            save.Margin = new Thickness(0, 8, 0, 0);
            page.ShowSheet(Ui.Label(fields.Length == 0 ? "Moja poznámka" : "Moje nastavenie", 20, true),
                stack, save, style: SheetStyle.PlanActions);
            return Task.CompletedTask;
        }

        async Task Save(ExerciseNoteDraft draft, bool close)
        {
            if (working || owner != Session.Person.Id) return;
            working = true;
            try
            {
                if (draft.Text != note)
                {
                    await workouts.SaveExerciseNoteAsync(owner, exercise.Id, optionId, draft.Text);
                    note = draft.Text;
                }
                if (close && host.IsLoaded) page.DismissSheet(false);
                Render();
            }
            finally { working = false; }
        }
    }

    private View SettingControls(string[] names, ExerciseNoteDraft draft, Func<string, int, Task> step)
    {
        var row = Ui.Row(names.Select(One).ToArray());
        row.ColumnSpacing = 8;
        return row;

        View One(string name)
        {
            var title = Ui.Label(name, 13);
            title.SetDynamicResource(Label.TextColorProperty, "PlanEquipment");
            title.HorizontalTextAlignment = TextAlignment.Center;
            var value = draft.Value(name);
            var label = Ui.Label(string.IsNullOrEmpty(value) ? "–" : value, 18, true);
            label.HorizontalTextAlignment = TextAlignment.Center;
            label.VerticalTextAlignment = TextAlignment.Center;
            var panel = new Grid { ColumnDefinitions = [new(44), new(GridLength.Star), new(44)] };
            panel.Add(Step(-1));
            panel.Add(label, 1);
            panel.Add(Step(1), 2);
            var stack = Ui.Stack(title, panel);
            stack.Spacing = -4;
            stack.Padding = new Thickness(0, 4, 0, 0);
            return FilterTile(stack, "Raised", 13);

            View Step(int direction)
            {
                var control = UI.Tap(new Grid { Children = { Ui.Icon(direction == 1 ? "Add" : "Minus", 14, "PlanLink") } },
                    (direction == 1 ? "Zvýšiť " : "Znížiť ") + name, () => step(name, direction));
                control.IsEnabled = draft.CanStep(name, direction);
                control.Opacity = control.IsEnabled ? 1 : .35;
                return control;
            }
        }
    }
}
