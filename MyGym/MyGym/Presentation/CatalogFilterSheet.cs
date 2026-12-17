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

    private Action CreateCatalogFilters(FeaturePage page, View opener, Func<CatalogFilterData> readData,
        CatalogFilters filters, Action reload)
    {
        // Work on a draft. The sheet can be swiped away without changing the catalog.
        var data = readData();
        var draft = filters.Selection;
        var descending = filters.Descending;
        var kind = new ContentView();
        var stage = new Grid { HeightRequest = 312, IsClippedToBounds = true };
        var targetTitle = FilterLabel("Zameranie", 16, true);
        var targetRows = new Grid { ColumnSpacing = 8, RowSpacing = 6 };
        for (int i = 0; i < 6; i++) targetRows.ColumnDefinitions.Add(new(GridLength.Star));
        var focus = Ui.Stack(targetTitle, targetRows);
        focus.Spacing = 6;
        focus.VerticalOptions = LayoutOptions.End;
        focus.IsVisible = false;
        var shown = Array.Empty<string>();
        var leftPins = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 2 };
        var rightPins = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 2 };
        var figure = new Grid
        {
            ColumnDefinitions = [new(new GridLength(24, GridUnitType.Star)), new(new GridLength(52, GridUnitType.Star)),
                new(new GridLength(24, GridUnitType.Star))],
            Padding = new Thickness(4, 0), IsClippedToBounds = true
        };
        figure.Add(leftPins);
        var map = new MuscleMap { Margin = new Thickness(0, 5) };
        figure.Add(map, 1);
        figure.Add(rightPins, 2);
        var strength = FilterTile(figure, "Raised", 18);
        var activities = new ContentView { VerticalOptions = LayoutOptions.Start };
        var activityTiles = new List<(string Group, Border Tile, Label Count, Border Check)>();
        stage.Add(strength);
        stage.Add(activities);
        stage.Add(focus);
        var partHeading = new ContentView();
        var part = Ui.Stack(partHeading, stage);
        part.Spacing = 0;
        var pins = new List<(Border Pin, Label Name, Label Count, View Check)>();
        var lastOptions = Array.Empty<string>();
        var focusButtons = new List<(Border Tile, Label Name)>();
        var inset = new Thickness(FeaturePage.FilterInset, 0);
        var gearHeading = new ContentView { Margin = inset };
        var choices = Array.Empty<CatalogFilterEquipment>();
        var slots = new List<GearSlot>();
        var cards = new List<GearCard>();
        var gear = new AbsoluteLayout { HeightRequest = 76 };
        var scrolling = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal, Content = gear, HeightRequest = 76,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, SafeAreaEdges = SafeAreaEdges.None
        };
        var left = EdgeFade(LayoutOptions.Start, "EquipmentFadeLeft");
        var right = EdgeFade(LayoutOptions.End, "EquipmentFadeRight");
        var viewport = new Grid { IsClippedToBounds = true, Children = { scrolling, left, right } };
        var previousRange = (-1, -1);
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
        var body = Ui.Stack(kind, part, gearSection, FilterTile(availability, "Raised"), sortRow);
        foreach (var row in body.Children.OfType<View>().Where(row => row != gearSection))
            row.Margin = inset;
        body.Spacing = 6;
        var apply = UI.Button("ApplyFilters", () =>
        {
            bool changed = draft != filters.Selection || descending != filters.Descending;
            filters.Selection = draft;
            filters.Descending = descending;
            page.DismissSheet();
            if (changed) reload();
            return Task.CompletedTask;
        }, true);
        map.PartTapped += group => { if (shown.Contains(group)) SetGroup(group); };
        scrolling.Scrolled += (_, _) => UpdateViewport();
        scrolling.SizeChanged += (_, _) => UpdateViewport();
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
        if (draft.Cardio != true) BuildActivities([.. ActivityPhotos.Keys]);
        PrepareFocusButtons(6);
        Render();
        var present = page.PrepareFilterSheet(FilterLabel("Filters", 23, true), body, apply, opener, reset);
        // Prepare the opposite segment's first viewport once, without fetching the entire inventory.
        var other = new CatalogSelection(Cardio: draft.Cardio != true, AvailableOnly: draft.AvailableOnly);
        var remaining = page.Width - inset.Left;
        foreach (var piece in EquipmentChoices(other))
        {
            if (remaining <= 0) break;
            var width = EquipmentWidth(piece);
            if (!cards.Any(c => c.Tile.BindingContext is GearSlot s && s.Piece.Id == piece.Id))
            {
                var card = EquipmentCard(other.Cardio);
                card.Tile.IsVisible = false;
                BindCard(card, new(-1, piece, new Rect(0, 0, width, 76)));
                cards.Add(card);
                gear.Add(card.Tile);
            }
            remaining -= width + 8;
        }
        return () =>
        {
            var current = readData();
            bool redrawSwitches = draft.Cardio != filters.Selection.Cardio || descending != filters.Descending;
            if (draft != filters.Selection || redrawSwitches || !ReferenceEquals(current, data))
            {
                data = current;
                draft = filters.Selection;
                descending = filters.Descending;
                available.IsToggled = draft.AvailableOnly;
                if (redrawSwitches) DrawSwitches();
                Render();
            }
            present();
            scrolling.Dispatcher.Dispatch(() => RevealSelection(false));
        };

        static BoxView EdgeFade(LayoutOptions edge, string resource)
        {
            var fade = new BoxView { WidthRequest = 24, HorizontalOptions = edge,
                InputTransparent = true, Opacity = 0 };
            fade.SetDynamicResource(VisualElement.BackgroundProperty, resource);
            Ui.Decoration(fade);
            return fade;
        }

        // Keep only the cards in the viewport and an extra card on each side. Reuse
        // their native controls and images when the exercise selection changes.
        void UpdateViewport()
        {
            double width = scrolling.Width > 0 ? scrolling.Width : page.Width;
            if (width <= 0) return;
            var x = Math.Clamp(scrolling.ScrollX, 0, Math.Max(0, gear.WidthRequest - width));
            left.Opacity = Math.Clamp(x / 18, 0, 1);
            right.Opacity = Math.Clamp((gear.WidthRequest - width - x) / 18, 0, 1);
            var first = slots.FindIndex(slot => slot.Bounds.Right >= x - 112);
            var last = slots.FindLastIndex(slot => slot.Bounds.Left <= x + width + 112);
            if (previousRange == (first, last) || first < 0) return;
            previousRange = (first, last);

            foreach (var card in cards)
                if (card.Tile.BindingContext is not GearSlot old || old.Index < first || old.Index > last ||
                    old != slots[old.Index])
                    card.Tile.IsVisible = false;

            for (var i = first; i <= last; i++)
            {
                var slot = slots[i];
                var card = cards.Find(c => c.Tile.BindingContext is GearSlot s && s.Piece.Id == slot.Piece.Id)
                    ?? cards.Find(c => !c.Tile.IsVisible && c.Cardio == draft.Cardio);
                if (card == null)
                {
                    card = EquipmentCard(draft.Cardio);
                    cards.Add(card);
                    gear.Add(card.Tile);
                }
                BindCard(card, slot);
                card.Tile.IsVisible = true;
                MarkEquipment(card, slot.Piece.Id == draft.EquipmentId);
            }
        }

        void BindCard(GearCard card, GearSlot slot)
        {
            if (card.Tile.BindingContext is not GearSlot current || current.Piece != slot.Piece)
            {
                card.Name.Text = slot.Piece.Name;
                card.Photo.Source = FilterPhotoSource(EquipmentPhoto(slot.Piece, data));
                SemanticProperties.SetDescription(card.Tile, slot.Piece.Name);
            }
            card.Tile.BindingContext = slot;
            AbsoluteLayout.SetLayoutBounds(card.Tile, slot.Bounds);
        }

        static void MarkEquipment(GearCard card, bool selected)
        {
            card.Highlight.IsVisible = card.Tick.IsVisible = selected;
            SemanticProperties.SetHint(card.Tile, selected ? Texts.Get("SelectedSegment") : "");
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
            var nextShown = groups.Where(g => counts[g] > 0 || g == draft.Group).ToArray();
            if (partHeading.Content is null || activities.IsVisible != cardio || !shown.SequenceEqual(nextShown))
            {
                shown = nextShown;
                var title = cardio ? "Aktivita" : "Partia";
                partHeading.Content = FilterHeading(title, $"Všetky ({shown.Length})", async () =>
                {
                    var value = await page.DisplayActionSheetAsync(title, "Zrušiť", null, ["Všetky", .. shown]);
                    if (value == "Všetky") SetGroup(null);
                    else if (shown.Contains(value)) SetGroup(value);
                });
            }

            var allFocus = draft with { Focus = null };
            string[] options = !cardio && draft.Group is null ? [] : data.Rows.Where(row => row.Match(allFocus).HasValue)
                .SelectMany(row => row.Focus).Distinct().OrderBy(f => FilterRank(FocusOrder, f)).ToArray();
            var columns = options.Length == 4 ? 2 : 3;
            var rows = (options.Length + columns - 1) / columns;
            if (activities.IsVisible != cardio || !lastOptions.SequenceEqual(options))
                ShowFocus(options, columns, cardio);
            foreach (var (tile, name) in focusButtons)
            {
                if (!tile.IsVisible) continue;
                bool active = name.Text == draft.Focus;
                tile.SetDynamicResource(VisualElement.BackgroundColorProperty, active ? "Selection" : "PlanField");
                name.SetDynamicResource(Label.TextColorProperty, active ? "PlanLink" : "Text");
                name.SetDynamicResource(Label.FontFamilyProperty, active ? "FontStrong" : "FontBody");
                SemanticProperties.SetHint(tile, active ? Texts.Get("SelectedSegment") : "");
            }
            strength.IsVisible = !cardio;
            activities.IsVisible = cardio;
            if (cardio)
            {
                map.StopZoom();
                focus.TranslationY = 0;
                if (!activityTiles.Select(tile => tile.Group).SequenceEqual(shown))
                    BuildActivities(shown);
                foreach (var (group, tile, number, check) in activityTiles)
                {
                    number.Text = FilterCount(counts[group]);
                    check.IsVisible = draft.Group == group;
                    SemanticProperties.SetDescription(tile, group + ", " + number.Text);
                    SemanticProperties.SetHint(tile, check.IsVisible ? Texts.Get("SelectedSegment") : "");
                }
            }
            else
            {
                UpdatePins(counts, count);
                int reserved = rows == 0 ? 0 : 38 + 50 * rows;
                map.SelectPart(draft.Group, draft.Focus, reserved, bottom =>
                {
                    leftPins.TranslationY = rightPins.TranslationY = -bottom / 2;
                    // Reveal the options only in space the figure has already vacated.
                    focus.TranslationY = Math.Max(0, reserved - bottom);
                });
            }
            RenderEquipment();
        }

        void BuildActivities(string[] groups)
        {
            activityTiles.Clear();
            var stack = Ui.Stack();
            stack.Spacing = 6;
            foreach (var row in groups.Chunk(3))
                stack.Add(Ui.Row(row.Select(group =>
                {
                    var content = new Grid { HeightRequest = 108 };
                    if (ActivityPhotos.TryGetValue(group, out var key))
                        content.Add(FilterPhoto(new Image { Source = FilterPhotoSource("plan-photos/" + key + ".jpg") }));
                    var number = FilterLabel("", 11);
                    var labels = Ui.Stack(FilterLabel(group, 13, true), number);
                    labels.Spacing = 0;
                    labels.VerticalOptions = LayoutOptions.End;
                    labels.Margin = new Thickness(8, 6);
                    foreach (var label in labels.Children.OfType<Label>()) label.TextColor = Colors.White;
                    content.Add(labels);
                    var check = FilterCheck();
                    content.Add(check);
                    var tile = FilterTile(content, "Raised");
                    activityTiles.Add((group, tile, number, check));
                    return (View)UI.Tap(tile, group, () =>
                    {
                        SetGroup(group);
                        return Task.CompletedTask;
                    });
                }).ToArray()));
            activities.Content = stack;
        }

        void UpdatePins(Dictionary<string, int> counts, int total)
        {
            var groups = shown.Take(6).ToArray();
            if (draft.Group is string current && !groups.Contains(current) && groups.Length > 0) groups[^1] = current;
            int split = (groups.Length + 1) / 2;
            if (pins.Count != groups.Length)
            {
                leftPins.Clear();
                rightPins.Clear();
                pins.Clear();
                for (int i = 0; i < groups.Length; i++)
                {
                    var name = FilterLabel("", 13, true, true);
                    var number = FilterLabel("", 12, false, true);
                    number.SetDynamicResource(Label.TextColorProperty, "PlanUnit");
                    var check = Ui.Icon("Check", 9, "PlanLink");
                    var line = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 2,
                        Children = { check, name } };
                    var labels = Ui.Stack(line, number);
                    labels.VerticalOptions = LayoutOptions.Center;
                    labels.Spacing = 0;
                    var pin = FilterTile(labels, null, 12);
                    pin.MinimumHeightRequest = 44;
                    (i < split ? leftPins : rightPins).Add(UI.Tap(pin, groups[i], () =>
                    {
                        SetGroup(name.Text);
                        return Task.CompletedTask;
                    }));
                    pins.Add((pin, name, number, check));
                }
            }
            for (int i = 0; i < groups.Length; i++)
            {
                var (pin, name, number, check) = pins[i];
                var group = groups[i];
                var active = draft.Group == group;
                number.Text = FilterCount(active ? total : counts[group]);
                SemanticProperties.SetDescription(pin, group + ", " + number.Text);
                if (name.Text == group && check.IsVisible == active) continue;
                name.Text = group;
                check.IsVisible = active;
                pin.SetDynamicResource(VisualElement.BackgroundColorProperty, active ? "Selection" : "Raised");
                name.SetDynamicResource(Label.TextColorProperty, active ? "PlanLink" : "Text");
                SemanticProperties.SetHint(pin, active ? Texts.Get("SelectedSegment") : "");
            }
        }

        void PrepareFocusButtons(int count)
        {
            while (focusButtons.Count < count)
            {
                var name = FilterLabel("", 13, center: true);
                var tile = FilterTile(name, "PlanField", 11);
                tile.Padding = new Thickness(3, 0);
                tile.IsVisible = false;
                focusButtons.Add((tile, name));
                targetRows.Add(UI.Tap(tile, "Zameranie", () =>
                {
                    draft = draft with { Focus = draft.Focus == name.Text ? null : name.Text };
                    Render();
                    return Task.CompletedTask;
                }));
            }
        }

        void ShowFocus(string[] options, int columns, bool cardio)
        {
            lastOptions = options;
            focus.IsVisible = options.Length > 0;
            if (!focus.IsVisible) return;
            targetTitle.Text = cardio ? "Spôsob cvičenia" : "Zameranie";
            focus.Padding = cardio ? Thickness.Zero : new Thickness(8, 0, 8, 8);
            PrepareFocusButtons(options.Length);
            int rows = (options.Length + columns - 1) / columns;
            while (targetRows.RowDefinitions.Count < rows) targetRows.RowDefinitions.Add(new(GridLength.Auto));
            while (targetRows.RowDefinitions.Count > rows) targetRows.RowDefinitions.RemoveAt(rows);
            for (int i = 0; i < focusButtons.Count; i++)
            {
                var (tile, name) = focusButtons[i];
                tile.IsVisible = i < options.Length;
                if (!tile.IsVisible) continue;
                name.Text = options[i];
                name.FontSize = options[i].Length > 13 ? 12 : 13;
                SemanticProperties.SetDescription(tile, name.Text);
                int span = 6 / Math.Min(columns, options.Length - i / columns * columns);
                Grid.SetRow(tile, i / columns);
                Grid.SetColumn(tile, i % columns * span);
                Grid.SetColumnSpan(tile, span);
            }
        }

        static int EquipmentWidth(CatalogFilterEquipment piece) =>
            piece.Name.Length switch { > 22 => 166, > 14 => 136, _ => 102 };

        CatalogFilterEquipment[] EquipmentChoices(CatalogSelection selection)
        {
            string[] priority = selection.Cardio == true ? ["treadmill", "bike", "rope", "elliptical", "stepmill"] :
                ["dumbbells", "bar", "bench", "decline", "incline", "press"];
            return data.EquipmentFor(selection).OrderBy(e => FilterRank(priority, e.ImageKey)).ToArray();
        }

        void RenderEquipment()
        {
            var next = EquipmentChoices(draft);
            gearSection.IsVisible = next.Length > 0;
            if (next.SequenceEqual(choices))
            {
                foreach (var card in cards)
                    if (card.Tile.BindingContext is GearSlot s) MarkEquipment(card, s.Piece.Id == draft.EquipmentId);
                return;
            }
            choices = next;
            slots.Clear();
            var start = inset.Left;
            foreach (var piece in choices)
            {
                var width = EquipmentWidth(piece);
                slots.Add(new(slots.Count, piece, new Rect(start, 0, width, 76)));
                start += width + 8;
            }
            gear.WidthRequest = start - 8 + inset.Right;
            previousRange = (-1, -1);
            UpdateViewport();
            if (scrolling.IsLoaded) scrolling.Dispatcher.Dispatch(() => RevealSelection(false));
            gearHeading.Content = FilterHeading("Vybavenie", $"Všetko ({choices.Length})", async () =>
            {
                var value = await page.DisplayActionSheetAsync("Vybavenie", "Zrušiť", null,
                    ["Všetko", .. choices.Select(e => e.Name)]);
                if (value == "Všetko") SetEquipment(null);
                else if (choices.FirstOrDefault(e => e.Name == value) is { } piece) SetEquipment(piece.Id);
                else return;
                RevealSelection(true);
            });
        }

        void RevealSelection(bool animated)
        {
            if (slots.Count == 0 || !scrolling.IsLoaded) return;
            var index = slots.FindIndex(slot => slot.Piece.Id == draft.EquipmentId);
            _ = scrolling.ScrollToAsync(index < 0 ? 0 : slots[index].Bounds.Left - inset.Left, 0, animated);
        }

        GearCard EquipmentCard(bool? cardio)
        {
            var photo = new Image();
            var highlight = new BoxView { InputTransparent = true };
            highlight.SetDynamicResource(VisualElement.BackgroundProperty, "EquipmentSelected");
            var name = FilterLabel("", 12, true);
            name.RemoveDynamicResource(Label.TextColorProperty);
            name.TextColor = Colors.White;
            name.VerticalOptions = LayoutOptions.End;
            name.Margin = new Thickness(9, 0, 6, 8);
            name.MaxLines = 2;
            name.LineBreakMode = LineBreakMode.TailTruncation;
            var tick = FilterCheck(inverted: true);
            var content = new Grid { IsClippedToBounds = true,
                Children = { FilterPhoto(photo, equipment: true), highlight, name, tick } };
            var tile = FilterTile(content, "Raised", 14);
            tile.HeightRequest = 76;
            UI.Tap(tile, "Vybavenie", () =>
            {
                if (tile.BindingContext is GearSlot item) SetEquipment(item.Piece.Id);
                return Task.CompletedTask;
            });
            return new(tile, photo, name, highlight, tick, cardio);
        }
    }

    private sealed record GearSlot(int Index, CatalogFilterEquipment Piece, Rect Bounds);
    private sealed record GearCard(Border Tile, Image Photo, Label Name, BoxView Highlight, Border Tick, bool? Cardio);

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

    private static string? EquipmentImagePath(string? imageKey) =>
        imageKey switch
        {
            "bike" => "plan-photos/2138.jpg", "rope" => "plan-photos/2612.jpg", "elliptical" => "plan-photos/2141.jpg",
            "stepmill" => "plan-photos/2311.jpg", "rack" => "plan-photos/3168.jpg", "decline" => "plan-photos/0033.jpg",
            "cable" => "equipment-media/functional-cable.png",
            "bar" or "bench" or "incline" or "dumbbells" or "lat" or "row" or "mat" or "press" or "treadmill" or
                "curl" or "extension" or "seatedcurl" or "abductor" or "adductor" or "hack" or "shoulder"
                => $"equipment-media/{imageKey}.png",
            _ => null
        };

    private static string? EquipmentPhoto(CatalogFilterEquipment equipment, CatalogFilterData data)
    {
        if (EquipmentImagePath(equipment.ImageKey) is { } file) return file;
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
