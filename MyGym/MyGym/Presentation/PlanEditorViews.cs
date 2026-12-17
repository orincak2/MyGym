using Microsoft.Maui.Controls.Shapes;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private sealed partial class PlanEditor
    {
        private static bool IsTimed(PlanItem item) => item.Option.Scheme is MeasurementScheme.Cardio or MeasurementScheme.Duration;
        private static string Clock(int seconds) => seconds == 0 ? "Bez pauzy" : $"{seconds / 60}:{seconds % 60:00}";
        private static int? RestValue(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            int seconds = ParseInt(value);
            Rules.Require(seconds is >= 0 and <= 7200, ErrorCode.Validation, "InvalidPrescription");
            return seconds;
        }

        internal static string Range(Target? value, decimal unit = 1) => value is null ? "" :
            value.Exact is { } n ? Number(n / unit) : $"{Number(value.Min / unit)}–{Number(value.Max / unit)}";

        private static Target? ReadTarget(string? text, decimal unit)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var ends = text.Trim().Replace('-', '–').Split('–');
            var min = ParseNumber(ends[0]);
            var max = ends.Length == 1 ? min : ParseNumber(ends[1]);
            Rules.Require(ends.Length <= 2 && min >= 0 && max >= min, ErrorCode.Validation, "InvalidPrescription");
            return new(min!.Value * unit, max!.Value * unit);
        }

        internal static string SetLines(PlanItem item)
        {
            if (item.Targets.Length == 0) return "Bez sérií";
            return string.Join("\n", item.Targets.Select((set, index) =>
            {
                var values = new List<string>();
                if (set.Kind != SetKind.Work) values.Add(KindInfo(set.Kind).Code);
                var load = set.Assistance is not null ? $"−{Range(set.Assistance)} kg" :
                    set.Load is null ? "" : item.Option.Unit == LoadUnit.Level ? $"Stupeň {Range(set.Load)}" : $"{Range(set.Load)} kg";
                if (set.Reps is not null)
                    values.Add(load.Length > 0 ? $"{load} × {Range(set.Reps)}" : $"{Range(set.Reps)} opak.");
                else if (load.Length > 0) values.Add(load);
                if (set.Seconds is not null) values.Add($"{Range(set.Seconds, 60)} min");
                if (set.Kilometers is not null) values.Add($"{Range(set.Kilometers)} km");
                if (values.Count == 0) values.Add(Texts.Get(set.Kind.ToString()));
                if (set.Side is Side.Left or Side.Right) values.Add(Texts.Get(set.Side.ToString()));
                return $"{index + 1}.  {string.Join(" · ", values)}";
            }));
        }

        private static Grid Photo(OptionSnapshot option, bool open) =>
            Photo(option, open ? PhotoStyle.Expanded : PhotoStyle.Compact);

        internal enum PhotoStyle { Compact, Expanded, Detail, Catalog }

        internal static Grid Photo(OptionSnapshot option, PhotoStyle style) =>
            Photo(option.ExerciseId, style, out _);

        internal static ImageSource? PhotoSource(Guid exerciseId)
        {
            // Imported catalogue IDs carry the four-digit source code (Import-Content.ps1).
            var key = exerciseId.ToString("D");
            return key.StartsWith("6ae14fea-82ea-4ea3-9000-00000000", StringComparison.Ordinal)
                ? ImageSource.FromStream(_ => FileSystem.OpenAppPackageFileAsync($"plan-photos/{key[^4..]}.jpg"))
                : null;
        }

        internal static Grid Photo(Guid exerciseId, PhotoStyle style, out Image? reusable)
        {
            var photo = new Grid { IsClippedToBounds = true, InputTransparent = true };
            var detail = style == PhotoStyle.Detail;
            var catalogCard = style == PhotoStyle.Catalog;
            var fadeBottom = style is PhotoStyle.Expanded or PhotoStyle.Detail;
            if (fadeBottom) { photo.HeightRequest = detail ? 100 : 124; photo.VerticalOptions = LayoutOptions.Start; }
            var layers = new AbsoluteLayout();
            reusable = PhotoSource(exerciseId) is { } source ? new Image { Source = source, Aspect = Aspect.AspectFill } : null;
            View image = (View?)reusable ?? new ReferenceArtView("home");
            image.Opacity = catalogCard ? .97 : detail ? .8 : fadeBottom ? .75 : .68;
            var width = detail ? .58 : fadeBottom ? .67 : .56;
            AbsoluteLayout.SetLayoutFlags(image, Microsoft.Maui.Layouts.AbsoluteLayoutFlags.All);
            AbsoluteLayout.SetLayoutBounds(image, new Rect(1, 0, width, 1));
            if (detail && image is Image)
            {
                // The bundled 4:3 exercise photos need different vertical crops in the wide header.
                // Keep the full source height and position the excess above/below the visible area.
                var focus = exerciseId.ToString("D")[^4..] switch
                {
                    "0739" => .32, // Leg press
                    "0289" => .13, // Dumbbells above the bench
                    "0861" => .18, // Seated row
                    "0684" => .01, // Treadmill
                    "0043" => .27, // Barbell squat
                    _ => .44
                };
                layers.IsClippedToBounds = true;
                layers.SizeChanged += (_, _) =>
                {
                    if (layers.Width <= 0 || layers.Height <= 0) return;
                    var height = Math.Max(1, layers.Width * width * .75 / layers.Height);
                    AbsoluteLayout.SetLayoutBounds(image, new Rect(1, focus, width, height));
                };
            }
            layers.Add(image);
            var side = new BoxView();
            var bottom = new BoxView();
            photo.Add(layers);
            photo.Add(side);
            if (fadeBottom) photo.Add(bottom);
            photo.PropertyChanged += (_, change) =>
            {
                if (change.PropertyName == nameof(VisualElement.BackgroundColor)) Fade();
            };
            photo.SetDynamicResource(VisualElement.BackgroundColorProperty, "Surface");
            Fade();
            Ui.Decoration(photo);
            return photo;

            void Fade()
            {
                var surface = photo.BackgroundColor ?? Color.FromArgb("#1C1C1E");
                // Start opaque over the edge of the photo and ease into the highlights.
                GradientStopCollection stops = catalogCard
                    ? [new(surface, (float)(1 - width)), new(surface.WithAlpha(.88f), .54f),
                        new(surface.WithAlpha(.42f), .68f), new(surface.WithAlpha(.05f), .85f),
                        new(surface.WithAlpha(.1f), 1)]
                    : detail
                    ? [new(surface, (float)(1 - width)), new(surface.WithAlpha(.78f), .55f),
                        new(surface.WithAlpha(.28f), .72f), new(surface.WithAlpha(0), .87f)]
                    : fadeBottom
                    ? [new(surface, (float)(1 - width)), new(surface.WithAlpha(.65f), .56f),
                        new(surface.WithAlpha(.10f), .8f), new(surface.WithAlpha(.5f), 1)]
                    : [new(surface, (float)(1 - width)), new(surface.WithAlpha(.97f), .52f),
                        new(surface.WithAlpha(.86f), .61f), new(surface.WithAlpha(.65f), .70f),
                        new(surface.WithAlpha(.42f), .79f), new(surface.WithAlpha(.25f), .90f),
                        new(surface.WithAlpha(.30f), 1)];
                side.Background = new LinearGradientBrush(stops, new Point(0, 0), new Point(1, 0));
                if (detail) bottom.Background = new LinearGradientBrush(
                    [new(surface.WithAlpha(0), .54f), new(surface.WithAlpha(.60f), .8f), new(surface, 1)],
                    new Point(0, 0), new Point(0, 1));
                else if (fadeBottom) bottom.Background = new LinearGradientBrush(
                    [new(surface.WithAlpha(0), .2f), new(surface.WithAlpha(.35f), .5f), new(surface, 1)],
                    new Point(0, 0), new Point(0, 1));
            }
        }

        private View ExerciseCard(PlanItem item)
        {
            var id = item.Id;
            var open = !ordering && expanded == id;
            var header = new Grid
            {
                Padding = new Thickness(16, open ? 10 : 9, ordering ? 0 : 12, open ? 0 : 9),
                ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 5,
                MinimumHeightRequest = open ? 56 : 80
            };
            var description = open || prescription is not null ? OptionName(item.Option) : SetLines(item);
            if (item.Superset is { } key)
            {
                var position = Array.FindIndex((sourceEditor ?? this).Items.Where(x => x.Superset == key).ToArray(), x => x.Id == id);
                description += "  ·\u00a0" + key + (position < 0 ? "" : (position + 1).ToString());
            }
            var text = Ui.Stack(Ui.Label(item.Option.Name, open ? 18 : 17, true), Ui.Label(description, 13, muted: true));
            text.Spacing = -1; text.VerticalOptions = open ? LayoutOptions.Start : LayoutOptions.Center;
            header.Add(text);
            if (ordering)
                header.Add(OrderControls(item), 1);
            else
            {
                var arrow = Ui.Icon("PlanChevron", 14);
                if (open) arrow.Rotation = 180;
                var circle = new Border
                {
                    Content = arrow, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 16 },
                    WidthRequest = 32, HeightRequest = 32,
                    VerticalOptions = open ? LayoutOptions.Start : LayoutOptions.Center, TranslationY = open ? -2 : 0
                };
                circle.SetAppThemeColor(VisualElement.BackgroundColorProperty, Colors.White.WithAlpha(.78f), Colors.Black.WithAlpha(.42f));
                if (open)
                {
                    // Keep the tap targets separate. Ui.Tap on the whole header
                    // would make the title transparent to touch and accessibility.
                    UI.Tap(text, "Info o cviku · " + item.Option.Name, () => ExerciseInfo(item.Option));
                    var collapse = new Grid { WidthRequest = 44, VerticalOptions = LayoutOptions.Start };
                    circle.HorizontalOptions = LayoutOptions.End;
                    collapse.Add(circle);
                    header.Add(UI.Tap(collapse, "Zbaliť · " + item.Option.Name, () => Toggle(id)), 1);
                    if (prescription is null && Items.Length > 1)
                        text.Behaviors.Add(new ReorderTouch(this, id, false));
                }
                else
                {
                    header.Add(circle, 1);
                    UI.Tap(header, item.Option.Name + ", " + description, () => Toggle(id));
                }
            }
            if (!open && prescription is null && Items.Length > 1)
                header.Behaviors.Add(new ReorderTouch(this, id, false));
            var body = Ui.Stack(header); body.Spacing = 0;
            if (prescription is null) body.Add(ExerciseNotes(item, header, open));
            if (open)
            {
                if (item.Targets.Length > 0) body.Add(Series(item));
                var actions = new Grid
                {
                    ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
                    Padding = new Thickness(15, 0, 14, 2)
                };
                var add = AddLink("Pridať sériu", () =>
                {
                    Read();
                    var current = Item(id);
                    var last = current.Targets.LastOrDefault();
                    var extra = last is null || last.Kind == SetKind.Warmup ? new SetTarget(SetKind.Work, item.Option.DefaultSide) :
                        last with { Kind = SetKind.Work, RestSeconds = null, IntermediateRestSeconds = null,
                            Note = null, RpeHalfPoints = null, DropParts = null };
                    Update(current with { Targets = [.. current.Targets, extra] });
                    Render(); return Task.CompletedTask;
                });
                add.HorizontalOptions = LayoutOptions.Start;
                actions.Add(add);
                if (prescription is null)
                {
                    var more = new Grid { WidthRequest = 44, Children = { Center("•••", 17, true) } };
                    actions.Add(UI.Tap(more, "Ďalšie možnosti · " + item.Option.Name, () => More(id)), 1);
                }
                else if (item.Id != prescription.Main.Id)
                    actions.Add(RemoveAlternativeButton(item), 1);
                body.Add(actions);
                if (prescription is null)
                    foreach (var alt in item.Alternatives) body.Add(AlternativeLink(item, alt));
                else if (item.Id != prescription.Main.Id && item.Targets.Length > 0)
                    body.Add(UI.TextButton("Vymazať série", () => ClearAlternative(item), "PlanLink"));
            }
            var surface = new Grid { IsClippedToBounds = true };
            surface.Add(Photo(item.Option, open));
            surface.Add(body);
            return Ui.Card(surface, 0, outlined: false);
        }

        private Grid NoteRow(string? text, Func<Task> click, bool pinned = false, bool collapsed = false)
        {
            var empty = string.IsNullOrWhiteSpace(text);
            var row = new Grid { Padding = new Thickness(16, 1), ColumnDefinitions = [new(16), new(GridLength.Star)], ColumnSpacing = 7 };
            row.Add(Ui.Icon(collapsed || pinned ? "Pin" : empty ? "AddNote" : "Pencil", 15, "PlanLink"));
            var note = Ui.Label(empty ? "Pridať poznámku" : text!, collapsed ? 14 : 13, empty);
            if (!empty) note.Text = text;
            if (empty) note.SetDynamicResource(Label.TextColorProperty, "PlanLink");
            note.MaxLines = 2; note.LineBreakMode = LineBreakMode.TailTruncation;
            note.VerticalOptions = LayoutOptions.Center;
            row.Add(note, 1);
            var action = pinned ? "Osobná poznámka k stroju" : "Upraviť poznámku k cviku";
            if (ordering) Ui.Decoration(row);
            else UI.Tap(row, empty ? "Pridať poznámku" : $"{action} · {text}", click);
            row.MinimumHeightRequest = collapsed ? 32 : 35;
            return row;
        }

        private static Grid Columns() => new()
        {
            ColumnDefinitions = [new(40), new(GridLength.Star), new(GridLength.Star), new(31)],
            ColumnSpacing = 7
        };

        private static Label Center(string label, double size = 12.5, bool bold = false, bool muted = true)
        {
            var value = Ui.Label(label, size, bold, muted);
            value.HorizontalTextAlignment = TextAlignment.Center; value.VerticalTextAlignment = TextAlignment.Center;
            return value;
        }

        private static Border Field(View view, double size = 35)
        {
            var slot = new Border
            {
                Content = view, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 },
                HeightRequest = size, VerticalOptions = LayoutOptions.Center, Padding = 0
            };
            slot.SetDynamicResource(VisualElement.BackgroundColorProperty, "PlanField");
            return slot;
        }

        private View StepButton(string caption, int direction, Func<Task> click)
        {
            var symbol = new Grid();
            symbol.Add(Stroke(16, 2));
            if (direction > 0) symbol.Add(Stroke(2, 16));
            var button = Field(symbol, 44);
            button.WidthRequest = 44;
            button.StrokeShape = new RoundRectangle { CornerRadius = 22 };
            return UI.Tap(button, (direction > 0 ? "Zvýšiť " : "Znížiť ") + caption, click);

            static BoxView Stroke(double width, double height)
            {
                var line = new BoxView
                {
                    WidthRequest = width, HeightRequest = height, CornerRadius = 1,
                    HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
                };
                line.SetDynamicResource(BoxView.ColorProperty, "PlanLink");
                return line;
            }
        }

        private static Entry SmallEntry(string caption, string value)
        {
            var input = Ui.Entry(caption, value, Keyboard.Numeric);
            input.Placeholder = "–"; input.ClearButtonVisibility = ClearButtonVisibility.Never;
            input.FontSize = 16; input.MinimumHeightRequest = 0; input.BackgroundColor = Colors.Transparent;
            input.VerticalTextAlignment = TextAlignment.Center; input.HorizontalTextAlignment = TextAlignment.Center;
            input.SetDynamicResource(Entry.FontFamilyProperty, "FontStrong");
            input.ReturnType = ReturnType.Done;
            input.Focused += (_, _) => input.Dispatcher.Dispatch(() =>
            {
                if (!input.IsFocused) return;
                input.CursorPosition = 0;
                input.SelectionLength = input.Text?.Length ?? 0;
            });
#if ANDROID
            input.HandlerChanged += (_, _) =>
            {
                if (input.Handler?.PlatformView is Android.Widget.EditText native)
                {
                    native.SetPadding(0, 0, 0, 0); native.SetMinHeight(0);
                    native.SetMinimumHeight(0); native.SetIncludeFontPadding(false);
                    native.Gravity = Android.Views.GravityFlags.Center;
                    native.LayoutChange += (_, _) =>
                    {
                        // Montserrat reserves space below the baseline that the digits never use.
                        if (native.Height <= 0 || native.Baseline < 0 || native.Paint is not { } paint) return;
                        using var bounds = new Android.Graphics.Rect();
                        paint.GetTextBounds("068", 0, 3, bounds);
                        var center = native.Baseline + (bounds.Top + bounds.Bottom) / 2f;
                        native.TranslationY = MathF.Round(native.Height / 2f - center);
                    };
                }
            };
#endif
            return input;
        }

        private View Series(PlanItem item)
        {
            var stack = new VerticalStackLayout { Spacing = 0, Padding = new Thickness(14, 5, 14, 0) };
            var cardio = item.Option.Scheme == MeasurementScheme.Cardio;
            var timed = IsTimed(item);
            var assist = item.Option.Scheme == MeasurementScheme.Assisted;
            string loadUnit = assist ? "Pomoc (kg)" : item.Option.Unit == LoadUnit.Level ? "Úroveň" : "kg";
            string first = timed ? "min" : loadUnit;
            string second = cardio ? "km" : timed ? "" : "Opakovania";
            var labels = Columns(); labels.MinimumHeightRequest = 24;
            labels.Add(Center("Séria")); labels.Add(Center(first), 1); labels.Add(Center(second), 2);
            stack.Add(labels);
            for (var i = 0; i < item.Targets.Length; i++)
            {
                var index = i; var target = item.Targets[i];
                var row = Columns(); row.MinimumHeightRequest = 42;
                var letter = Badge(target.Kind);
                var kind = new Grid { Children = { letter } };
                row.Add(UI.Tap(kind, Texts.Get(target.Kind.ToString()), () => ChooseType(item.Id, index)));
                row.Add(Cell(first, timed ? target.Seconds : assist ? target.Assistance : target.Load, timed ? 60 : 1,
                    (t, value) => timed ? t with { Seconds = value } : assist ? t with { Assistance = value } : t with { Load = value }), 1);
                if (second.Length > 0)
                    row.Add(Cell(second, cardio ? target.Kilometers : target.Reps, 1,
                        (t, value) => cardio ? t with { Kilometers = value } : t with { Reps = value }), 2);
                var detail = new Grid { Children = { Ui.Icon("Next", 11, "Muted") } };
                row.Add(UI.Tap(detail, $"Detail {index + 1}. série", () => EditSet(item.Id, index)), 3);
                stack.Add(row);
                if (i + 1 < item.Targets.Length || (sourceEditor ?? this).Items[^1].Id != (prescription?.Main.Id ?? item.Id))
                    stack.Add(Pause(item, i));

                View Cell(string caption, Target? value, decimal scale, Func<SetTarget, Target?, SetTarget> set)
                {
                    var initial = Range(value, scale);
                    var input = SmallEntry($"{index + 1}. séria, {caption}", initial);
                    input.TextChanged += (_, _) => dirty = true;
                    readers.Add(() =>
                    {
                        if (initial == input.Text) return;
                        var next = ReadTarget(input.Text, scale);
                        EditTarget(item.Id, index, t => set(t, next));
                        initial = input.Text ?? "";
                    });
                    return Field(input);
                }
            }
            return stack;
        }

        private void EditTarget(Guid id, int index, Func<SetTarget, SetTarget> update)
        {
            var item = Item(id);
            var targets = item.Targets.ToArray();
            targets[index] = update(targets[index]);
            Update(item with { Targets = targets });
        }

        private View Pause(PlanItem item, int index)
        {
            var row = new Grid();
            var intermediate = item.Superset is not null && (sourceEditor ?? this).Items.SkipWhile(x => x.Id != item.Id).Skip(1)
                .Any(x => x.Superset == item.Superset && x.Targets.Length > index);
            var fallback = intermediate ? 0 : DefaultRest(item);
            var target = item.Targets[index];
            var own = intermediate ? target.IntermediateRestSeconds : target.RestSeconds;
            Entry? editing = null;
            var modified = false;
            Show();
            readers.Add(() => { if (editing is not null) Set(modified ? RestValue(editing.Text) : own); });
            return row;

            void Set(int? value)
            {
                if (editing is { IsFocused: true } field)
                {
                    // Closing a focused field otherwise moves the keyboard to the first weight.
                    _ = field.HideSoftInputAsync(CancellationToken.None);
                    field.Unfocus();
                }
                if (value != own)
                    EditTarget(item.Id, index, x => intermediate ? x with { IntermediateRestSeconds = value } : x with { RestSeconds = value });
                own = value;
                editing = null;
                Show();
            }
            void Show()
            {
                row.Clear();
                var seconds = own ?? fallback;
                var gap = new Grid { ColumnDefinitions = [new(GridLength.Star), new(48), new(GridLength.Star)], MinimumHeightRequest = 23 };
                var value = Center(seconds == 0 ? "＋" : Clock(seconds), 12.5);
                value.SetDynamicResource(Label.TextColorProperty, "PlanLink");
                var center = new HorizontalStackLayout { Spacing = 3, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
                if (seconds == 0) center.Add(Ui.Icon("Clock", 13, "Muted"));
                center.Add(value);
                gap.Add(Line()); gap.Add(center, 1); gap.Add(Line(), 2);
                UI.Tap(gap, $"Pauza po {index + 1}. sérii, {Clock(seconds)}", () =>
                {
                    Read();
                    var actions = new Grid { ColumnDefinitions = [new(44), new(44), new(GridLength.Star), new(44)] };
                    var input = SmallEntry("RestSeconds", (seconds == 0 ? Math.Max(1, fallback) : seconds).ToString(Texts.Slovak));
                    editing = input; modified = false;
                    input.TextChanged += (_, _) => { modified = true; dirty = true; };
                    var field = Field(input);
                    field.WidthRequest = 75;
                    var group = new HorizontalStackLayout { Spacing = 5, HorizontalOptions = LayoutOptions.Center };
                    group.Add(field); group.Add(Center("s", 14));
                    actions.Add(UI.IconButton("NoRest", "Odstrániť pauzu", () => { Set(0); return Task.CompletedTask; }, color:"Accent"));
                    actions.Add(UI.IconButton("Reset", "Obnoviť predvolený čas", () => { Set(null); return Task.CompletedTask; }, color:"Muted"), 1);
                    actions.Add(group, 2);
                    actions.Add(UI.IconButton("Check", "Potvrdiť pauzu", Apply), 3);
                    input.Completed += (_, _) => _ = UI.GuardAsync(Apply);
                    row.Clear(); row.Add(actions);
                    input.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(70), () =>
                    {
                        if (editing == input && input.IsLoaded) input.Focus();
                    });
                    return Task.CompletedTask;

                    Task Apply()
                    {
                        if (editing is not null) Set(modified || seconds == 0 ? RestValue(input.Text) : own);
                        return Task.CompletedTask;
                    }
                });
                gap.MinimumHeightRequest = 23;
                row.Add(gap);
            }
            static BoxView Line()
            {
                var line = new BoxView { HeightRequest = .75, VerticalOptions = LayoutOptions.Center, Opacity = .3 };
                line.SetDynamicResource(BoxView.ColorProperty, "Accent"); return line;
            }
        }

        internal static (string Code, string Color, string Hint) KindInfo(SetKind kind) => kind switch
        {
            SetKind.Warmup => ("R", "#FFB365", "Ľahšia úvodná séria pred pracovnými sériami."),
            SetKind.Top => ("T", "#FF6677", "Hlavná ťažká séria cviku. Po nej môže nasledovať ľahšia séria back-off."),
            SetKind.BackOff => ("B", "#8ABAFF", "Ľahšia pracovná séria po top sete."),
            SetKind.Drop => ("D", "#C399FF", "Postupne znižuješ záťaž bez pauzy. Pauza príde až po poslednej časti."),
            SetKind.Failure => ("F", "#FF8B96", "Sériu končíš, keď už ďalšie opakovanie s rovnakou technikou nedokončíš."),
            _ => ("S", "#E9E9EF", "Bežná pracovná séria s plánovanou váhou a počtom opakovaní.")
        };

        private static Border Badge(SetKind kind)
        {
            var (letter, hex, _) = KindInfo(kind);
            var text = Center(letter, 15, true, false);
            var color = Color.FromArgb(hex);
            if (kind != SetKind.Work)
            {
                text.RemoveDynamicResource(Label.TextColorProperty);
                text.SetAppThemeColor(Label.TextColorProperty, color.WithLuminosity(.33f), color);
            }
            var frame = Field(text, 32);
            frame.HorizontalOptions = LayoutOptions.Center;
            frame.WidthRequest = 32;
            frame.RemoveDynamicResource(VisualElement.BackgroundColorProperty);
            frame.SetAppThemeColor(VisualElement.BackgroundColorProperty, Colors.Black.WithAlpha(.08f), color.WithAlpha(.12f));
            return frame;
        }

        private Task EditSet(Guid id, int index)
        {
            Read();
            var item = Item(id);
            var target = item.Targets[index];
            var edit = TargetEditor(item.Option, target);
            var note = Ui.Editor("SetNote", target.Note);
            note.MaxLength = 260;
            var rpe = Ui.Entry("Cieľová náročnosť (RPE)", Number(target.RpeHalfPoints / 2m), Keyboard.Numeric);
            note.BackgroundColor = Colors.Transparent;
            rpe.BackgroundColor = Colors.Transparent;
            var comment = Field(note, 88);
            comment.Padding = new Thickness(10, 4);
            var scoreField = Field(rpe, 48);
            scoreField.Padding = new Thickness(10, 0);
            var content = Ui.Stack(edit.Layout, Ui.Label("Poznámka k sérii", 14, true), comment, scoreField);
            content.Spacing = 8;
            var parts = new List<Func<Measurements>>();
            if (target.Kind == SetKind.Drop && !IsTimed(item))
            {
                var rows = new VerticalStackLayout { Spacing = 4 };
                void AddPart(Measurements part)
                {
                    var assisted = item.Option.Scheme == MeasurementScheme.Assisted;
                    var level = item.Option.Unit == LoadUnit.Level;
                    var weight = Ui.Entry(level ? "UnitLevel" : "kg", Number(assisted ? part.AssistanceGrams / 1000m :
                        level ? part.Load : part.Load / 1000m), Keyboard.Numeric);
                    var reps = Ui.Entry("Reps", Number(part.Reps), Keyboard.Numeric);
                    Measurements ReadPart()
                    {
                        var load = ParseNumber(weight.Text);
                        int? value = load is null ? null : level ? decimal.ToInt32(load.Value) : Rules.Grams(load.Value);
                        return new(ParseInt(reps.Text ?? ""), assisted ? null : value, assisted ? value : null);
                    }
                    var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(44)], ColumnSpacing = 6 };
                    row.Add(weight); row.Add(reps, 1);
                    row.Add(UI.IconButton("Trash", "Remove", () =>
                    {
                        rows.Remove(row); parts.Remove(ReadPart); return Task.CompletedTask;
                    }), 2);
                    rows.Add(row);
                    parts.Add(ReadPart);
                }
                foreach (var part in target.DropParts ?? []) AddPart(part);
                content.Add(rows);
                content.Add(UI.TextButton("AddDropPart", () => { AddPart(new()); return Task.CompletedTask; }, "Accent"));
            }
            var remove = UI.TextButton("Odstrániť", async () =>
            {
                if (!await UI.ConfirmAsync("Odstrániť sériu?", item.Option.Name)) return;
                Update(item with { Targets = item.Targets.Where((_, n) => n != index).ToArray() });
                page.DismissSheet(false); Render();
            }, "Accent");
            remove.IsEnabled = item.Targets.Length > 1;
            content.Add(Ui.Row(UI.TextButton("Duplikovať", () => Apply(true)), remove));
            var heading = Ui.Label($"{index + 1}. séria", 19, true);
            heading.VerticalOptions = LayoutOptions.Center;
            page.ShowSheet(heading, content, UI.Button("Hotovo", () => Apply(false), true),
                style: SheetStyle.PlanActions);
            return Task.CompletedTask;

            Task Apply(bool duplicate)
            {
                var next = edit.Read();
                var score = ParseNumber(rpe.Text) * 2;
                Rules.Require(score is null || score is >= 2 and <= 20 && score == decimal.Truncate(score.Value),
                    ErrorCode.Validation, "InvalidRpe");
                var values = item.Targets.ToList();
                values[index] = next with { Note = string.IsNullOrWhiteSpace(note.Text) ? null : note.Text.Trim(),
                    RpeHalfPoints = (int?)score, DropParts = next.Kind == SetKind.Drop && parts.Count > 0 ? parts.Select(f => f()).ToArray() : null };
                if (duplicate) values.Insert(index + 1, values[index]);
                var updated = item with { Targets = [.. values] };
                Rules.ValidatePlan(new("Rozpis", [days[day] with { Items = [updated] }]), false);
                Update(updated);
                page.DismissSheet(false);
                Render();
                return Task.CompletedTask;
            }
        }
    }
}
