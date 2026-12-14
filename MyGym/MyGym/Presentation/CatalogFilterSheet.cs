using Microsoft.Maui.Controls.Shapes;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private static readonly string[] MuscleGroups = ["Ramená", "Hrudník", "Ruky", "Chrbát", "Brucho", "Nohy", "Krk"];
    private static readonly Dictionary<string, string> ActivityPhotos = new()
    {
        ["Beh"] = "0684", ["Chôdza"] = "3666", ["Bicykel"] = "2138", ["Schody"] = "2311",
        ["Skoky"] = "2612", ["Dynamické"] = "0630"
    };
    private static readonly string[] FocusOrder =
    [
        "Horná časť", "Horné", "Stred", "Dolná časť", "Dolné", "Pílovitý sval",
        "Biceps", "Triceps", "Predlaktie", "Predné", "Bočné", "Zadné",
        "Predné stehná", "Zadné stehná", "Zadok", "Vnútorné stehná", "Vonkajšie stehná", "Lýtka",
        "Na stroji", "Bez stroja"
    ];

    private void ShowCatalogFilters(FeaturePage page, Button opener, CatalogFilterData data,
        CatalogFilters filters, Func<Task> reload)
    {
        // Work on a draft. The sheet can be swiped away without changing the catalog.
        var draft = filters.Selection;
        var descending = filters.Descending;
        var kind = new ContentView();
        var part = new ContentView();
        var focus = new ContentView();
        var inset = new Thickness(FeaturePage.FilterInset, 0);
        var gearHeading = new ContentView { Margin = inset };
        var gear = new HorizontalStackLayout { Spacing = 8, Padding = inset };
        var photos = new List<(double Start, double End, Image Photo, CatalogFilterEquipment Equipment)>();
        var scrolling = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal, Content = gear,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, SafeAreaEdges = SafeAreaEdges.None,
            HeightRequest = 76
        };
        var left = EdgeFade(LayoutOptions.Start, "EquipmentFadeLeft");
        var right = EdgeFade(LayoutOptions.End, "EquipmentFadeRight");
        var viewport = new Grid { IsClippedToBounds = true, Children = { scrolling, left, right } };
        scrolling.Scrolled += (_, _) => UpdateViewport();
        scrolling.SizeChanged += (_, _) => UpdateViewport();
        gear.SizeChanged += (_, _) => UpdateViewport();
        var gearSection = Ui.Stack(gearHeading, viewport);
        gearSection.Spacing = 0;
        var available = new Switch { IsToggled = draft.AvailableOnly, VerticalOptions = LayoutOptions.Center, ThumbColor = Colors.White };
        available.SetDynamicResource(Switch.OnColorProperty, "Accent");
        SemanticProperties.SetDescription(available, "Len dostupné vo fitku");
        var availability = new Grid { ColumnDefinitions = [new(22), new(GridLength.Star), new(GridLength.Auto)],
            ColumnSpacing = 8, Padding = new Thickness(14, 0, 6, 0), MinimumHeightRequest = 46 };
        availability.Add(Ui.Icon("Location", 16));
        availability.Add(FilterLabel("Len dostupné vo fitku", 14), 1);
        availability.Add(available, 2);
        var order = new ContentView();
        var sortRow = Ui.Row(FilterLabel("Radenie", 16, true), order);
        var body = Ui.Stack(kind, part, focus, gearSection, FilterTile(availability, "Raised"), sortRow);
        foreach (var row in body.Children.OfType<View>().Where(row => row != gearSection))
            row.Margin = inset;
        body.Spacing = 6;
        var apply = UI.Button("ApplyFilters", async () =>
        {
            filters.Selection = draft;
            filters.Descending = descending;
            page.DismissSheet();
            await reload();
        }, true);
        var choices = Array.Empty<CatalogFilterEquipment>();
        var tiles = new List<(Guid Id, Border Tile, View Highlight, View Tick)>();
        var reset = UI.TextButton("Vymazať", () =>
        {
            draft = new();
            descending = false;
            available.IsToggled = draft.AvailableOnly;
            DrawSwitches();
            Render();
            return Task.CompletedTask;
        }, "PlanLink");
        reset.Padding = 0;
        reset.MinimumHeightRequest = 44;
        available.Toggled += (_, e) =>
        {
            if (draft.AvailableOnly == e.Value) return;
            draft = draft with { AvailableOnly = e.Value };
            Render();
        };
        DrawSwitches();
        Render();
        page.ShowSheet(FilterLabel("Filters", 23, true), body, apply, opener, SheetStyle.Filters, reset);

        static BoxView EdgeFade(LayoutOptions edge, string resource)
        {
            var fade = new BoxView { WidthRequest = 24, HorizontalOptions = edge,
                InputTransparent = true, Opacity = 0 };
            fade.SetDynamicResource(VisualElement.BackgroundProperty, resource);
            Ui.Decoration(fade);
            return fade;
        }

        void UpdateViewport()
        {
            var x = scrolling.ScrollX;
            var width = scrolling.Width;
            if (width <= 0) return;
            var remaining = gear.Width - width - x;
            left.Opacity = Math.Clamp(x / 18, 0, 1);
            right.Opacity = Math.Clamp(remaining / 18, 0, 1);

            // Load the visible cards and their neighbours, without decoding the entire gym inventory.
            foreach (var (start, end, photo, equipment) in photos)
                if (start < x + 2 * width && end > x - width && photo.Source is null)
                    photo.Source = FilterPhotoSource(EquipmentPhoto(equipment, data));
        }

        void DrawSwitches()
        {
            kind.Content = UI.PillSegments("Silové", "Kardio", draft.Cardio == true, cardio =>
            {
                if (draft.Cardio != cardio)
                {
                    draft = new(Cardio: cardio, AvailableOnly: draft.AvailableOnly);
                    Render();
                }
                return Task.CompletedTask;
            }, accentSelection: true, insetTrack: true);
            order.Content = UI.PillSegments("A–Z", "Z–A", descending, reverse =>
            {
                descending = reverse;
                return Task.CompletedTask;
            }, compact: true);
        }

        void SetGroup(string? group)
        {
            draft = draft with { Group = draft.Group == group ? null : group, Focus = null };
            Render();
        }

        void SetEquipment(Guid? id)
        {
            draft = draft with { EquipmentId = draft.EquipmentId == id ? null : id };
            Render();
        }

        void Render()
        {
            draft = data.Reconcile(draft);
            var count = data.Count(draft);
            apply.Text = "Zobraziť " + FilterCount(count);
            apply.IsEnabled = count > 0;
            var cardio = draft.Cardio == true;
            var baseSelection = draft with { Group = null, Focus = null };
            var groups = (cardio ? ActivityPhotos.Keys.AsEnumerable() : MuscleGroups)
                .Concat(data.Rows.Where(r => r.Cardio == cardio).Select(r => r.Group))
                .Where(g => !string.IsNullOrWhiteSpace(g)).Distinct().ToArray();
            var counts = groups.ToDictionary(g => g, g => data.Count(baseSelection with { Group = g }));
            var shown = groups.Where(g => counts[g] > 0 || g == draft.Group).ToArray();
            var title = cardio ? "Aktivita" : "Partia";
            var groupHeader = FilterHeading(title, $"Všetky ({shown.Length})", async () =>
            {
                var value = await page.DisplayActionSheetAsync(title, "Zrušiť", null, ["Všetky", .. shown]);
                if (value == "Všetky") SetGroup(null);
                else if (shown.Contains(value)) SetGroup(value);
            });
            var panel = cardio ? Activities() : Figure();
            var section = Ui.Stack(groupHeader, panel);
            section.Spacing = 0;
            part.Content = section;

            var allFocus = draft with { Focus = null };
            var options = data.Rows.Where(row => row.Match(allFocus).HasValue)
                .SelectMany(row => row.Focus).Distinct().OrderBy(f => FilterRank(FocusOrder, f)).ToArray();
            focus.IsVisible = (cardio || draft.Group is not null) && options.Length > 0;
            if (focus.IsVisible)
            {
                var target = Ui.Stack(FilterLabel(cardio ? "Spôsob cvičenia" : "Zameranie", 17, true));
                target.Spacing = 6;
                var columns = options.Length == 4 ? 2 : 3;
                foreach (var row in options.Chunk(columns))
                {
                    var cells = row.Select(value =>
                    {
                        var active = draft.Focus == value;
                        var label = FilterLabel(value, value.Length > 13 ? 12 : 13, active, true);
                        if (active) label.SetDynamicResource(Label.TextColorProperty, "PlanLink");
                        var tile = FilterTile(label, active ? "Selection" : "PlanField", 11);
                        tile.Padding = new Thickness(3, 0);
                        return (View)UI.Tap(tile, value, () =>
                        {
                            draft = draft with { Focus = active ? null : value };
                            Render();
                            return Task.CompletedTask;
                        });
                    }).ToArray();
                    target.Add(Ui.Row(cells));
                }
                focus.Content = target;
            }
            RenderEquipment();

            View Figure()
            {
                var cells = new Grid { ColumnDefinitions = [new(new GridLength(29, GridUnitType.Star)),
                    new(new GridLength(42, GridUnitType.Star)), new(new GridLength(29, GridUnitType.Star))],
                    Padding = new Thickness(5, 0), HeightRequest = 160, IsClippedToBounds = true };
                var map = new MuscleMap(draft.Group, draft.Focus, g =>
                {
                    if (shown.Contains(g)) SetGroup(g);
                });
                cells.Add(map, 1);
                var pins = shown.Take(6).ToList();
                if (draft.Group is string current && !pins.Contains(current) && pins.Count > 0) pins[^1] = current;
                int split = (pins.Count + 1) / 2;
                for (int i = 0; i < 2; i++)
                {
                    var side = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
                    foreach (var group in pins.Skip(i * split).Take(split))
                    {
                        var active = draft.Group == group;
                        var name = FilterLabel(group, 13, true, true);
                        if (active) name.SetDynamicResource(Label.TextColorProperty, "PlanLink");
                        var number = FilterLabel(FilterCount(active ? count : counts[group]), 12, false, true);
                        number.SetDynamicResource(Label.TextColorProperty, "PlanUnit");
                        var line = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 2 };
                        if (active) line.Add(Ui.Icon("Check", 9, "PlanLink"));
                        line.Add(name);
                        var labels = Ui.Stack(line, number);
                        labels.VerticalOptions = LayoutOptions.Center;
                        labels.Spacing = 0;
                        var pin = FilterTile(labels, active ? "Selection" : null, 13);
                        pin.HeightRequest = 48;
                        side.Add(UI.Tap(pin, group + ", " + number.Text, () => { SetGroup(group); return Task.CompletedTask; }));
                    }
                    cells.Add(side, i * 2);
                }
                return FilterTile(cells, "Raised", 18);
            }

            View Activities()
            {
                var stack = Ui.Stack();
                stack.Spacing = 6;
                foreach (var row in shown.Chunk(3))
                    stack.Add(Ui.Row(row.Select(group =>
                    {
                        var content = new Grid { HeightRequest = 76 };
                        if (ActivityPhotos.TryGetValue(group, out var key))
                            content.Add(FilterPhoto(new Image { Source = FilterPhotoSource("plan-photos/" + key + ".jpg") }));
                        var labels = Ui.Stack(FilterLabel(group, 13, true), FilterLabel(FilterCount(counts[group]), 11));
                        labels.Spacing = 0;
                        labels.VerticalOptions = LayoutOptions.End;
                        labels.Margin = new Thickness(8, 6);
                        foreach (var label in labels.Children.OfType<Label>()) label.TextColor = Colors.White;
                        content.Add(labels);
                        if (draft.Group == group) content.Add(FilterCheck());
                        return (View)UI.Tap(FilterTile(content, "Raised"), group, () =>
                        {
                            SetGroup(group);
                            return Task.CompletedTask;
                        });
                    }).ToArray()));
                return stack;
            }
        }

        void RenderEquipment()
        {
            string[] priority = draft.Cardio == true ? ["treadmill", "bike", "rope", "elliptical", "stepmill"] :
                ["dumbbells", "bar", "bench", "decline", "incline", "press"];
            var next = data.EquipmentFor(draft).OrderBy(e => FilterRank(priority, e.ImageKey)).ToArray();
            gearSection.IsVisible = next.Length > 0;
            if (!next.SequenceEqual(choices))
            {
                choices = next;
                photos.Clear();
                gear.Clear();
                tiles.Clear();
                var start = gear.Padding.Left;
                foreach (var equipment in choices)
                {
                    var content = new Grid { HeightRequest = 76, IsClippedToBounds = true };
                    var photo = new Image();
                    content.Add(FilterPhoto(photo, equipment: true));
                    var highlight = new BoxView { InputTransparent = true };
                    highlight.SetDynamicResource(VisualElement.BackgroundProperty, "EquipmentSelected");
                    content.Add(highlight);
                    var name = FilterLabel(equipment.Name, 12, true);
                    name.RemoveDynamicResource(Label.TextColorProperty);
                    name.TextColor = Colors.White;
                    name.VerticalOptions = LayoutOptions.End;
                    name.Margin = new Thickness(9, 0, 6, 8);
                    name.MaxLines = 2;
                    name.LineBreakMode = LineBreakMode.TailTruncation;
                    content.Add(name);
                    var tick = FilterCheck(inverted: true);
                    content.Add(tick);
                    var tile = FilterTile(content, "Raised", 14);
                    tile.WidthRequest = equipment.Name.Length switch { > 22 => 166, > 14 => 136, _ => 102 };
                    photos.Add((start, start + tile.WidthRequest, photo, equipment));
                    start += tile.WidthRequest + gear.Spacing;
                    tiles.Add((equipment.Id, tile, highlight, tick));
                    gear.Add(UI.Tap(tile, equipment.Name, () =>
                    {
                        SetEquipment(equipment.Id);
                        return Task.CompletedTask;
                    }));
                }
                scrolling.Dispatcher.Dispatch(() => RevealSelection(false));
            }
            foreach (var (id, tile, highlight, tick) in tiles)
            {
                highlight.IsVisible = tick.IsVisible = draft.EquipmentId == id;
                SemanticProperties.SetHint(tile, tick.IsVisible ? Texts.Get("SelectedSegment") : "");
            }
            gearHeading.Content = FilterHeading("Vybavenie", $"Všetko ({choices.Length})", async () =>
            {
                var value = await page.DisplayActionSheetAsync("Vybavenie", "Zrušiť", null,
                    ["Všetko", .. choices.Select(e => e.Name)]);
                if (value == "Všetko") SetEquipment(null);
                else if (choices.FirstOrDefault(e => e.Name == value) is { } piece) SetEquipment(piece.Id);
                else return;
                RevealSelection(true);
            });

            void RevealSelection(bool animated)
            {
                var index = photos.FindIndex(p => p.Equipment.Id == draft.EquipmentId);
                var offset = index < 0 ? 0 : photos[index].Start - gear.Padding.Left;
                _ = scrolling.ScrollToAsync(offset, 0, animated);
                UpdateViewport();
            }
        }
    }

    private View FilterHeading(string title, string choice, Func<Task> open)
    {
        var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
            Margin = new Thickness(0, -4) };
        row.Add(FilterLabel(title, 17, true));
        var button = new HorizontalStackLayout { Spacing = 7, VerticalOptions = LayoutOptions.Center };
        var label = FilterLabel(choice, 13);
        label.SetDynamicResource(Label.TextColorProperty, "PlanUnit");
        button.Add(label);
        button.Add(Ui.Icon("Down", 10, "PlanUnit"));
        row.Add(UI.Tap(button, choice, open), 1);
        return row;
    }

    private static int FilterRank(string[] order, string? value) =>
        Array.IndexOf(order, value) is var i && i >= 0 ? i : int.MaxValue;

    private static string FilterCount(int count) => count switch
    {
        1 => "1 cvik", >= 2 and <= 4 => $"{count} cviky", _ => $"{count} cvikov"
    };

    private static Label FilterLabel(string text, double size, bool bold = false, bool center = false)
    {
        var label = Ui.Label(text, size, bold);
        label.VerticalTextAlignment = TextAlignment.Center;
        label.VerticalOptions = LayoutOptions.Center;
        if (center) label.HorizontalTextAlignment = TextAlignment.Center;
        return label;
    }

    private static Border FilterTile(View content, string? fill, double radius = 15)
    {
        var tile = new Border { Content = content, StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = radius } };
        if (fill is not null) tile.SetDynamicResource(VisualElement.BackgroundColorProperty, fill);
        return tile;
    }

    private static Border FilterCheck(bool inverted = false)
    {
        var tick = FilterTile(Ui.Icon("Check", 10, inverted ? "Accent" : "OnAccent"), inverted ? null : "Accent", 10);
        if (inverted) tick.BackgroundColor = Colors.White;
        tick.WidthRequest = tick.HeightRequest = 19;
        tick.Margin = 4;
        tick.HorizontalOptions = LayoutOptions.End;
        tick.VerticalOptions = LayoutOptions.Start;
        tick.InputTransparent = true;
        return tick;
    }

    private static string? EquipmentPhoto(CatalogFilterEquipment equipment, CatalogFilterData data)
    {
        var file = equipment.ImageKey switch
        {
            "bike" => "plan-photos/2138.jpg", "rope" => "plan-photos/2612.jpg", "elliptical" => "plan-photos/2141.jpg",
            "stepmill" => "plan-photos/2311.jpg", "rack" => "plan-photos/3168.jpg", "decline" => "plan-photos/0033.jpg",
            "cable" => "equipment-media/functional-cable.png",
            "bar" or "bench" or "incline" or "dumbbells" or "lat" or "row" or "mat" or "press" or "treadmill" or
                "curl" or "extension" or "seatedcurl" or "abductor" or "adductor" or "hack" or "shoulder"
                => $"equipment-media/{equipment.ImageKey}.png",
            _ => null
        };
        if (file is not null) return file;
        // When the gym has no product shot, show the equipment used in an actual exercise.
        var example = data.Rows.Where(row => row.Setups.Any(setup => setup.Contains(equipment.Id)))
            .Select(row => row.ExerciseId.ToString("D"))
            .FirstOrDefault(id => id.StartsWith("6ae14fea-82ea-4ea3-9000-00000000", StringComparison.Ordinal));
        return example is null ? null : $"plan-photos/{example[^4..]}.jpg";
    }

    private static ImageSource FilterPhotoSource(string? file) => file is null
        ? ImageSource.FromFile("free_weights.png")
        : ImageSource.FromStream(_ => FileSystem.OpenAppPackageFileAsync(file));

    private static View FilterPhoto(Image photo, bool equipment = false)
    {
        photo.Aspect = Aspect.AspectFill;
        photo.InputTransparent = true;
        var fade = new BoxView { Background = new LinearGradientBrush(
            [new(Colors.Black.WithAlpha(equipment ? .02f : .12f), 0), new(Colors.Black.WithAlpha(.26f), .38f),
                new(Colors.Black.WithAlpha(.89f), 1)], new Point(.65, 0), new Point(.35, 1)), InputTransparent = true };
        return new Grid { Children = { photo, fade } };
    }
}
