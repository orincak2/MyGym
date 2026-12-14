using Microsoft.Maui.Controls.Shapes;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private sealed partial class PlanEditor
    {
        private Task ChooseType(Guid id, int index)
        {
            Read();
            var item = Item(id);
            var current = item.Targets[index];
            var content = new VerticalStackLayout { Spacing = 3 };
            var subtitle = Center($"{index + 1}. séria · {item.Option.Name}", 13);
            subtitle.Margin = new Thickness(6, 0, 6, 10);
            content.Add(subtitle);
            var hints = new List<(View Row, Label Hint, string Description)>();
            SetKind[] types = IsTimed(item) ? [SetKind.Work, SetKind.Warmup] :
                [SetKind.Work, SetKind.Warmup, SetKind.Top, SetKind.BackOff, SetKind.Drop, SetKind.Failure];
            foreach (var kind in types)
            {
                var selected = kind == current.Kind;
                var title = kind == SetKind.Drop ? "Drop set" : Texts.Get(kind.ToString());
                var label = Ui.Label(title, 15, true);
                var explanation = kind == SetKind.Work && IsTimed(item)
                    ? "Hlavná časť cviku podľa plánovaného času alebo vzdialenosti."
                    : KindInfo(kind).Hint;
                var hint = Ui.Label(explanation, 13, muted: true);
                hint.IsVisible = false;
                var text = Ui.Stack(label, hint);
                text.Spacing = 2;
                text.VerticalOptions = LayoutOptions.Center;
                var option = new Grid
                {
                    ColumnDefinitions = [new(32), new(GridLength.Star), new(20)],
                    ColumnSpacing = 12, Padding = new Thickness(10, 8)
                };
                option.Add(Badge(kind));
                option.Add(text, 1);
                if (selected) option.Add(Ui.Icon("Check", 16, "PlanLink"), 2);
                var row = new Border
                {
                    StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 14 }, Content = option
                };
                if (selected) row.SetDynamicResource(VisualElement.BackgroundColorProperty, "Selection");
                var description = selected ? title + ", vybrané" : title;
                hints.Add((row, hint, description));
                content.Add(UI.Tap(row, description, async () =>
                {
                    if (!selected && current.DropParts is { Length: > 0 } &&
                        !await UI.ConfirmAsync("Zmeniť typ série?", "Ďalšie časti drop setu sa odstránia.")) return;
                    page.DismissSheet(false);
                    if (selected) return;
                    EditTarget(id, index, s => s with { Kind = kind, DropParts = null });
                    Render();
                    if (kind == SetKind.Drop) await EditSet(id, index);
                }));
            }
            var help = UI.GlassIconButton("Info", "Vysvetlenia typov sérií", () =>
            {
                var visible = !hints[0].Hint.IsVisible;
                foreach (var (row, hint, description) in hints)
                {
                    hint.IsVisible = visible;
                    SemanticProperties.SetDescription(row, visible ? $"{description}. {hint.Text}" : description);
                }
                return Task.CompletedTask;
            }, 14, compact: true);
            page.ShowSheet(Center("SetType", 19, true, false), content, style: SheetStyle.Menu, leading: help);
            return Task.CompletedTask;
        }

        private Task Panel(string title, View content, View? footer = null)
        {
            var heading = Ui.Label(title, 19, true);
            heading.VerticalOptions = LayoutOptions.Center;
            if (footer is not null) footer.Margin = new Thickness(0, 10, 0, 0);
            page.ShowSheet(heading, content, footer, style: SheetStyle.PlanActions);
            return Task.CompletedTask;
        }

        private Task Run(Func<Task> action)
        {
            page.DismissSheet(false);
            return action();
        }

        private View ActionRow(string icon, string title, Func<Task> run, string? value = null,
            bool highlighted = false, string? detail = null)
        {
            var row = new Grid
            {
                ColumnDefinitions = [new(22), new(GridLength.Star), new(GridLength.Auto)],
                ColumnSpacing = 13, Padding = new Thickness(4, 6)
            };
            var label = Ui.Label(title, 16);
            label.VerticalOptions = LayoutOptions.Center;
            if (highlighted) label.SetDynamicResource(Label.TextColorProperty, "PlanLink");
            row.Add(Ui.Icon(icon, 18, highlighted ? "PlanLink" : "Muted"));
            if (detail is null) row.Add(label, 1);
            else
            {
                var text = Ui.Stack(label, Ui.Label(detail, 13, muted: true));
                text.Spacing = 1;
                row.Add(text, 1);
            }
            if (value is not null) row.Add(Center(value, 15), 2);
            return UI.Tap(row, string.Join(", ", new[] { title, value, detail }.Where(s => s is not null)), () => Run(run));
        }

        private Task ConfirmChange(string title, string message, string accept, Func<Task> change) =>
            Panel(title, Ui.Label(message, 15, muted: true), UI.Button(accept, () => Run(change), true));

        private Task EditDefaultRest(PlanItem item)
        {
            var inherited = Preferences.Default.Get("mygym.rest.seconds", 90);
            var initial = item.DefaultRestSeconds?.ToString(Texts.Slovak) ?? "";
            var input = SmallEntry("RestSeconds", initial);
            input.Placeholder = inherited.ToString(Texts.Slovak);
            var preview = Ui.Label(Clock(DefaultRest(item)), 14, muted: true);
            var actions = new VerticalStackLayout { Spacing = 4 };
            actions.Add(ActionRow("NoRest", "Bez pauzy", () => Save(0)));
            actions.Add(ActionRow("Reset", "Použiť čas z profilu", () => Save(null), Clock(inherited)));
            var content = Ui.Stack(Ui.Label("Pre série bez vlastnej pauzy", 14, muted: true),
                StepInput("Sekundy", input, 15, 0, 7200, inherited, preview), actions);
            content.Spacing = 8;
            input.TextChanged += (_, e) =>
            {
                var text = e.NewTextValue;
                preview.Text = string.IsNullOrWhiteSpace(text) ? Clock(inherited)
                    : int.TryParse(text, out var n) && n is >= 0 and <= 7200 ? Clock(n) : "0 až 7 200 s";
            };
            return Panel("Pauza pri cviku", content, UI.Button("Hotovo", () => Save(RestValue(input.Text)), true));

            Task Save(int? seconds)
            {
                page.DismissSheet(false);
                if (seconds != item.DefaultRestSeconds)
                {
                    Update(item with { DefaultRestSeconds = seconds });
                    Render();
                }
                return Task.CompletedTask;
            }
        }

        private static Grid StepRow(string label, Entry input, View less, View more, Label? preview = null)
        {
            var row = new Grid
            {
                ColumnDefinitions = [new(GridLength.Star), new(44), new(72), new(44)],
                ColumnSpacing = 6, MinimumHeightRequest = 44
            };
            var caption = Ui.Stack(Ui.Label(label, 16));
            caption.Spacing = 0;
            if (preview is not null) caption.Add(preview);
            caption.VerticalOptions = LayoutOptions.Center;
            row.Add(caption);
            row.Add(less, 1);
            row.Add(input, 2);
            row.Add(more, 3);
            return row;
        }

        private View StepInput(string label, Entry input, int step, int min, int max, int fallback, Label? preview = null)
        {
            return StepRow(label, input, StepButton(label, -1, () => Change(-step)),
                StepButton(label, 1, () => Change(step)), preview);

            Task Change(int amount)
            {
                var number = string.IsNullOrWhiteSpace(input.Text) ? fallback : ParseInt(input.Text);
                input.Text = Math.Clamp((long)number + amount, min, max).ToString(Texts.Slovak);
                return Task.CompletedTask;
            }
        }

        private Task PresetAsync(PlanItem item)
        {
            var choices = new VerticalStackLayout { Spacing = 5 };
            choices.Add(ActionRow("Repeat", "Rovnaké série", () =>
            {
                var count = SmallEntry("Počet sérií", Math.Clamp(item.Targets.Length, 1, 99).ToString(Texts.Slovak));
                var content = Ui.Stack(StepInput("Počet sérií", count, 1, 1, 99, 1),
                    Ui.Label("Prvá pracovná séria nahradí aktuálny rozpis vo zvolenom počte.", 14, muted: true));
                return Panel("Rovnaké série", content, UI.Button("Nahradiť série", () =>
                {
                    var n = ParseInt(count.Text ?? "");
                    Rules.Require(n is >= 1 and <= 99, ErrorCode.Validation, "InvalidNumber");
                    var first = item.Targets.FirstOrDefault(t => t.Kind != SetKind.Warmup) ?? new(SetKind.Work, item.Option.DefaultSide);
                    return Apply(Enumerable.Repeat(first with { Kind = SetKind.Work, DropParts = null }, n).ToArray());
                }, true));
            }, detail: "Zopakovať prvú pracovnú sériu"));
            choices.Add(ActionRow("Add", "Pridať rozcvičku",
                () => Apply([new(SetKind.Warmup, item.Option.DefaultSide), .. item.Targets]),
                detail: "Vložiť pred prvú sériu"));
            if (!IsTimed(item))
                choices.Add(ActionRow("Layers", "Top set + back-off", () =>
                    ConfirmChange("Zmeniť rozpis?", "Rozcvička, top set a back-off nahradia aktuálne série.", "Nahradiť série",
                        () => Apply([For(SetKind.Warmup), For(SetKind.Top), For(SetKind.BackOff)])),
                    detail: "Rozcvička, hlavná a ľahšia séria"));
            return Panel("Vzor sérií", choices);

            SetTarget For(SetKind kind) => item.Targets.FirstOrDefault(t => t.Kind == kind) ?? new(kind, item.Option.DefaultSide);
            Task Apply(SetTarget[] targets)
            {
                page.DismissSheet(false);
                Update(item with { Targets = targets });
                Render();
                return Task.CompletedTask;
            }
        }

        private Task PairAsync(PlanItem item)
        {
            if (item.Superset is not null)
                return ConfirmChange("Rozpojiť supersériu?", "Všetky cviky zo skupiny " + item.Superset + " zostanú v pláne samostatne.",
                    "Rozpojiť", () =>
                    {
                        Replace(Items.Select(t => t.Superset == item.Superset ? t with { Superset = null } : t).ToArray());
                        Render();
                        return Task.CompletedTask;
                    });
            var choices = new VerticalStackLayout { Spacing = 5 };
            foreach (var mate in Items.Where(x => x.Id != item.Id && x.Superset is null))
                choices.Add(ActionRow("Link", mate.Option.Name, () =>
                {
                    var key = Enumerable.Range(1, Items.Length + 1).Select(n => n <= 26 ? ((char)(64 + n)).ToString() : $"S{n}")
                        .First(k => Items.All(x => x.Superset != k));
                    var copy = Items.Where(x => x.Id != mate.Id).ToList();
                    var index = copy.FindIndex(x => x.Id == item.Id);
                    copy[index] = item with { Superset = key };
                    copy.Insert(index + 1, mate with { Superset = key });
                    Replace([.. copy]);
                    Render();
                    return Task.CompletedTask;
                }, detail: OptionName(mate.Option)));
            if (choices.Count == 0) choices.Add(Ui.Label("Najprv pridaj ďalší voľný cvik.", 15, muted: true));
            return Panel("Spojiť do supersérie", choices);
        }

        private Task More(Guid id)
        {
            Read();
            var item = Item(id);
            var menu = new VerticalStackLayout { Spacing = 2 };
            var blocks = Groups();
            var pos = blocks.FindIndex(g => g.Contains(item));
            if (blocks.Count > 1)
            {
                var moves = Ui.Row(MoveButton(-1), MoveButton(1));
                moves.Margin = new Thickness(0, 5, 0, 9);
                menu.Add(moves);
            }

            menu.Add(ActionRow("InfoCircle", "Info o cviku", () => ExerciseInfo(item.Option)));
            menu.Add(ActionRow("Clock", "Pauza pri cviku", () => EditDefaultRest(item), Clock(DefaultRest(item))));
            menu.Add(ActionRow("Layers", "Vzor sérií", () => PresetAsync(item)));
            menu.Add(item.Superset is null
                ? ActionRow("Link", "Spojiť do supersérie", () => PairAsync(item))
                : ActionRow("Unlink", "Rozpojiť supersériu", () => PairAsync(item)));
            var alternatives = new PlanPrescriptionDraft(item);
            if (alternatives.CanAdd)
                menu.Add(ActionRow("Add", Texts.Get("AddAlternative"), () => ShowAlternativePicker(alternatives), highlighted: true));
            Separate();
            menu.Add(ActionRow("Pencil", "Poznámka v tomto pláne", () => EditNoteAsync(id)));
            if (owner == app.Session.Person.Id) menu.Add(ActionRow("Pin", "Pripnúť k stroju", () => PinAsync(item)));
            Separate();
            menu.Add(ActionRow("Trash", Texts.Get("RemoveExercise"), () =>
                ConfirmChange("Odstrániť cvik?", item.Option.Name, "Odstrániť", () =>
                {
                    var rest = Items.Where(x => x.Id != item.Id).ToArray();
                    if (item.Superset is not null && rest.Count(x => x.Superset == item.Superset) == 1)
                        rest = rest.Select(x => x.Superset == item.Superset ? x with { Superset = null } : x).ToArray();
                    Replace(rest);
                    expanded = null;
                    Render();
                    return Task.CompletedTask;
                }), highlighted: true));
            return Panel(item.Option.Name, menu);

            View MoveButton(int offset)
            {
                var target = pos + offset;
                var enabled = target >= 0 && target < blocks.Count;
                var caption = offset < 0 ? "Vyššie" : "Nižšie";
                var row = new HorizontalStackLayout
                {
                    HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Spacing = 7,
                    Children = { Ui.Icon(offset < 0 ? "MoveUp" : "MoveDown", 15), Center(caption, 14, true, false) }
                };
                var button = new Border
                {
                    Content = row, StrokeThickness = 0, IsEnabled = enabled, Opacity = enabled ? 1 : .38,
                    StrokeShape = new RoundRectangle { CornerRadius = 14 }
                };
                button.SetDynamicResource(VisualElement.BackgroundColorProperty, "PlanField");
                return UI.Tap(button, caption, () => enabled ? Run(() => Move(id, blocks[target][0].Id)) : Task.CompletedTask);
            }

            void Separate()
            {
                var divider = Ui.Divider();
                divider.Opacity = .24;
                divider.Margin = new Thickness(4, 5);
                menu.Add(divider);
            }
        }
    }
}
