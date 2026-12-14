using Microsoft.Maui.Controls.Shapes;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private sealed partial class PlanEditor
    {
        // Cards are rebuilt on every expansion. Share in-flight reads as well as completed
        // results and keep private machine settings out of the plan document.
        private readonly Dictionary<(Guid Exercise, Guid Option), Task<string?>> pins = [];
        private readonly SemaphoreSlim pinReads = new(3);

        private async Task<string?> GetPinAsync(OptionSnapshot option)
        {
            if (owner != app.Session.Person.Id) return null;
            var key = (option.ExerciseId, option.OptionId);
            if (!pins.TryGetValue(key, out var pending)) pins[key] = pending = LoadAsync();
            try { return await pending; }
            catch
            {
                if (pins.GetValueOrDefault(key) == pending) pins.Remove(key);
                throw;
            }

            async Task<string?> LoadAsync()
            {
                await pinReads.WaitAsync();
                try { return await workouts.GetExerciseNoteAsync(owner, option.ExerciseId, option.OptionId); }
                finally { pinReads.Release(); }
            }
        }

        private View ExerciseNotes(PlanItem item, Grid header, bool open)
        {
            var notes = new VerticalStackLayout { Spacing = 0 };
            var hasNote = !string.IsNullOrWhiteSpace(item.Note);
            if (open || hasNote)
                notes.Add(NoteRow(item.Note, () => EditNoteAsync(item.Id), collapsed: !open));
            if (!open && hasNote) FitPreview();

            if (owner == app.Session.Person.Id) notes.Loaded += LoadPin;
            return notes;

            void FitPreview()
            {
                header.MinimumHeightRequest = 0;
                header.Padding = new Thickness(16, 10, ordering ? 0 : 12, 0);
                notes.Padding = new Thickness(0, 0, 0, 6);
            }

            async void LoadPin(object? sender, EventArgs args)
            {
                string? pin;
                try { pin = await GetPinAsync(item.Option); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); return; }
                if (!notes.IsLoaded || string.IsNullOrWhiteSpace(pin) || owner != app.Session.Person.Id) return;
                notes.Loaded -= LoadPin;
                if (!open && item.Note == pin) return;
                if (!open) FitPreview();
                notes.Add(NoteRow(pin, () => PinAsync(Item(item.Id)), pinned: true, collapsed: !open));
            }
        }

        private Task EditNoteAsync(Guid id)
        {
            Read();
            var item = Item(id);
            ShowNoteEditor(item, item.Note, personal: false);
            return Task.CompletedTask;
        }

        private async Task PinAsync(PlanItem item)
        {
            if (owner != app.Session.Person.Id) return;
            Read();
            var note = await GetPinAsync(item.Option);
            if (owner == app.Session.Person.Id && !page.HasPanel && Items.Any(x => x.Id == item.Id))
                ShowNoteEditor(Item(item.Id), note, personal: true);
        }

        private void ShowNoteEditor(PlanItem item, string? original, bool personal)
        {
            var option = item.Option;
            var title = personal ? "Poznámka k stroju" : "Poznámka k cviku";
            var subtitle = personal ? $"{OptionName(option)} · Len pre mňa" : option.Name;
            var header = Ui.Stack(Ui.Label(title, 19, true), Ui.Label(subtitle, 13, muted: true));
            header.Spacing = 0;
            header.Margin = new Thickness(0, 3, 0, 6);

            var limit = personal ? int.MaxValue : 400;
            var draft = new ExerciseNoteDraft(original, option.Scheme);
            var editor = Ui.Editor("Napíš vlastnú poznámku…", original);
            editor.AutoSize = EditorAutoSizeOption.Disabled;
            editor.HeightRequest = 80;
            editor.FontSize = 16;
            editor.MaxLength = limit;
            editor.BackgroundColor = Colors.Transparent;
            editor.VerticalTextAlignment = TextAlignment.Start;
            SemanticProperties.SetDescription(editor, title);
            var field = Rounded(editor, 16, new Thickness(12, 6));
            var content = new VerticalStackLayout { Spacing = 8 };
            var fields = new Dictionary<string, (Entry Input, View Less, View More)>();
            var syncing = false;
            var warning = Ui.Label("Poznámka môže mať najviac 400 znakov.", 13);
            warning.SetDynamicResource(Label.TextColorProperty, "Error");
            warning.IsVisible = false;

            foreach (var name in draft.Shortcuts)
            {
                var input = SmallEntry(name, draft.Value(name));
                input.MinimumHeightRequest = 44;
                input.FontSize = 17;
                var less = StepButton(name, -1, () => Step(name, -1));
                var more = StepButton(name, 1, () => Step(name, 1));
                content.Add(StepRow(name, input, less, more));
                fields.Add(name, (input, less, more));
                input.TextChanged += (_, e) =>
                {
                    if (syncing) return;
                    Sync(() =>
                    {
                        warning.IsVisible = !draft.TrySet(name, e.NewTextValue, limit);
                        if (warning.IsVisible) input.Text = e.OldTextValue;
                        else editor.Text = draft.Text;
                    });
                };
            }
            field.Margin = new Thickness(0, 5, 0, 0);
            content.Add(field);
            content.Add(warning);
            var saveNote = UI.Button("Uložiť poznámku", SaveNote, true);
            saveNote.Margin = new Thickness(0, 9, 0, 0);
            editor.TextChanged += (_, e) =>
            {
                if (syncing) return;
                Sync(() =>
                {
                    draft = new ExerciseNoteDraft(e.NewTextValue, option.Scheme);
                    warning.IsVisible = false;
                });
            };
            Sync();
            page.ShowSheet(header, content, saveNote, style: SheetStyle.PlanActions);

            void Sync(Action? change = null)
            {
                syncing = true;
                try
                {
                    change?.Invoke();
                    foreach (var (key, (input, less, more)) in fields)
                    {
                        var value = draft.Value(key);
                        if ((input.Text ?? "") != value) input.Text = value;
                        less.IsEnabled = draft.CanStep(key, -1);
                        more.IsEnabled = draft.CanStep(key, 1);
                        less.Opacity = less.IsEnabled ? 1 : .45;
                        more.Opacity = more.IsEnabled ? 1 : .45;
                    }
                }
                finally { syncing = false; }
            }

            Task Step(string name, int direction)
            {
                Sync(() =>
                {
                    warning.IsVisible = !draft.TryStep(name, direction, limit);
                    if (!warning.IsVisible) editor.Text = draft.Text;
                });
                return Task.CompletedTask;
            }

            async Task SaveNote()
            {
                var result = editor.Text?.Trim() ?? "";
                if (result == (original ?? ""))
                {
                    page.DismissSheet(false);
                    return;
                }
                if (personal)
                {
                    if (owner != app.Session.Person.Id) return;
                    await workouts.SaveExerciseNoteAsync(owner, option.ExerciseId, option.OptionId, result);
                    pins[(option.ExerciseId, option.OptionId)] = Task.FromResult<string?>(result);
                }
                else
                {
                    Rules.Require(result.Length <= 400, ErrorCode.Validation, "InvalidPrescription");
                    Update(Item(item.Id) with { Note = result.Length == 0 ? null : result });
                }
                if (editor.IsLoaded) page.DismissSheet(false);
                Render();
            }

            static Border Rounded(View child, int radius, Thickness padding)
            {
                var panel = new Border
                {
                    Content = child, Padding = padding, StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = radius }
                };
                panel.SetDynamicResource(VisualElement.BackgroundColorProperty, "PlanField");
                return panel;
            }
        }
    }
}
