using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private const int CatalogPageSize = 32;
    private CatalogFilters _browseFilters = new();
    private bool _catalogShowsEquipment;

    private async Task<FeatureContent> CatalogLandingAsync(CancellationToken ct)
    {
        var heading = new Grid { ColumnDefinitions = [new(GridLength.Star), new(44)] };
        var title = Ui.Label("Catalog", 31, true);
        title.VerticalOptions = LayoutOptions.Center;
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
        heading.Add(title);
        if (!_catalogShowsEquipment)
            heading.Add(UI.AddButton("OwnExercise", () => PushAsync(PersonalExercisePage())), 1);

        var header = Ui.Stack(heading, UI.Segments(
            UI.Button("Exercises", () => ChangeSectionAsync(false), !_catalogShowsEquipment),
            UI.Button("Equipment", () => ChangeSectionAsync(true), _catalogShowsEquipment)));
        header.Spacing = 10;
        if (_catalogShowsEquipment)
            return EquipmentCatalog(header, await catalog.GetEquipmentAsync(Gym.Id, ct));

        var firstPage = await catalog.SearchExercisesAsync(ExerciseQuery(Gym.Id, _browseFilters, 0), ct);
        ct.ThrowIfCancellationRequested();
        return ExerciseCatalog(_browseFilters, exercise => PushAsync(ExercisePage(exercise.Id)), header, firstPage);

        Task ChangeSectionAsync(bool equipment)
        {
            if (_catalogShowsEquipment == equipment || Foreground() is not FeaturePage page)
                return Task.CompletedTask;
            _catalogShowsEquipment = equipment;
            return page.ReloadAsync();
        }
    }

    private FeatureContent EquipmentCatalog(VerticalStackLayout header, Equipment[] equipment)
    {
        var search = Ui.Entry("Hľadať vybavenie");
        header.Add(Ui.Card(search, 6));
        header.Margin = new Thickness(20, 12, 20, 8);
        var list = CatalogViewport();
        list.ItemTemplate = new DataTemplate(() =>
        {
            var name = Ui.Label("", 17, true);
            name.SetBinding(Label.TextProperty, static (Equipment item) => item.Name);
            var row = new Grid { ColumnDefinitions = [new(36), new(GridLength.Star), new(24)], ColumnSpacing = 10 };
            row.Add(Ui.Icon("Catalog", 25, "Muted"));
            row.Add(name, 1);
            row.Add(Ui.Icon("Next", 17), 2);
            var card = Ui.Card(row, 12);
            UI.Tap(row, "Equipment", () => row.BindingContext is Equipment item
                ? PushAsync(EquipmentDetailPage(item.Id)) : Task.CompletedTask, card);
            row.BindingContextChanged += (_, _) =>
            {
                if (row.BindingContext is Equipment item) SemanticProperties.SetDescription(row, item.Name);
            };
            return card;
        });
        var empty = Ui.Label("NoEquipment", muted: true);
        empty.Margin = new Thickness(20, 4);
        search.TextChanged += (_, _) => Render();
        Render();
        return new FeatureContent(list, Header: header, Status: empty);

        void Render()
        {
            var matches = equipment.Where(item => item.Name.Contains(search.Text?.Trim() ?? "",
                StringComparison.CurrentCultureIgnoreCase)).ToArray();
            list.ItemsSource = matches;
            empty.IsVisible = matches.Length == 0;
        }
    }

    private FeaturePage ExercisePicker(string title, Func<OptionSnapshot, Task> selected, bool modal = false)
    {
        var filters = new CatalogFilters();
        return LayoutPage(title, _ => Task.FromResult(ExerciseCatalog(filters, exercise =>
            PushAsync(OptionPicker(exercise.Id, selected, modal)))));
    }

    private static CatalogQuery ExerciseQuery(Guid gymId, CatalogFilters filters, int offset)
    {
        var selection = filters.Selection;
        return new CatalogQuery(gymId, filters.Search, Scope: filters.FavoritesOnly ? CatalogScope.Favorites : CatalogScope.All,
            Availability: selection.AvailableOnly ? Availability.Available : null, Offset: offset, Limit: CatalogPageSize,
            Cardio: selection.Cardio, EquipmentId: selection.EquipmentId, Descending: filters.Descending,
            TargetGroup: selection.Group, Focus: selection.Focus);
    }

    private FeatureContent ExerciseCatalog(CatalogFilters filters, Func<Exercise, Task> select,
        VerticalStackLayout? header = null, CatalogItem[]? firstPage = null)
    {
        var gymId = Gym.Id;
        var epoch = _generation;
        var search = new SearchBar { Placeholder = Texts.Get("SearchExercise"), Text = filters.Search };
        SemanticProperties.SetDescription(search, search.Placeholder);
        var items = new System.Collections.ObjectModel.ObservableCollection<CatalogItem>(firstPage ?? []);
        var list = CatalogViewport();
        list.ItemsSource = items;
        list.RemainingItemsThreshold = 5;

        var status = Ui.Label("", 14, muted: true);
        var state = Ui.Stack(status);
        state.Spacing = 2;
        state.Margin = new Thickness(20, 0, 20, 6);
        state.IsVisible = firstPage is { Length: 0 };

        var itemsEnded = firstPage is not null && firstPage.Length < CatalogPageSize;
        CancellationTokenSource? activeQuery = null;
        Button? retry = null;
        retry = UI.TextButton("Retry", () => LoadAsync(reset: items.Count == 0));
        state.Add(retry);
        if (firstPage is not null)
        {
            retry.IsVisible = false;
            status.Text = Texts.Get("NoExercises");
        }
        Button? favorite = null;
        favorite = UI.OutlineButton("Obľúbené", async () =>
        {
            filters.FavoritesOnly = !filters.FavoritesOnly;
            UpdateFavoriteFilter();
            await LoadAsync(reset: true);
        });
        UpdateFavoriteFilter();
        header ??= Ui.Stack();
        header.Spacing = 10;
        header.Margin = new Thickness(20, 6, 20, 8);
        header.Add(Ui.Card(search, 0));
        Button? filterButton = null;
        filterButton = UI.OutlineButton("Filters", OpenFiltersAsync);
        header.Add(Ui.Row(favorite, filterButton));

        async Task OpenFiltersAsync()
        {
            if (Foreground() is not FeaturePage page || page.HasPanel) return;
            search.Unfocus();
            var text = search.Text ?? "";
            var favorites = filters.FavoritesOnly;
            var data = await catalog.GetCatalogFiltersAsync(gymId, text, favorites);
            if (page != Foreground() || epoch != _generation || _gym?.Id != gymId ||
                text != (search.Text ?? "") || favorites != filters.FavoritesOnly || !list.IsLoaded) return;
            ShowCatalogFilters(page, filterButton!, data, filters, () =>
            {
                filters.Search = text;
                return LoadAsync(reset: true);
            });
        }

        list.ItemTemplate = new DataTemplate(() =>
        {
            var name = Ui.Label("", 16, true);
            name.SetBinding(Label.TextProperty, static (CatalogItem item) => item.Exercise.Name);
            var details = Ui.Label("", 13, muted: true);
            var text = Ui.Stack(name, details);
            text.Spacing = 4;
            text.VerticalOptions = LayoutOptions.Center;
            var thumbnail = new ContentView { WidthRequest = 62, HeightRequest = 66 };
            var target = new Grid { ColumnDefinitions = [new(62), new(GridLength.Star)], ColumnSpacing = 10 };
            target.Add(thumbnail);
            target.Add(text, 1);
            var heart = UI.IconButton("Heart", "AddFavorite", async () =>
            {
                if (target.BindingContext is not CatalogItem item || epoch != _generation)
                    return;
                await catalog.SetExerciseFavoriteAsync(gymId, item.Exercise.Id, !item.Favorite);
                await LoadAsync(reset: true);
            });
            var row = new Grid
            {
                ColumnDefinitions = [new(GridLength.Star), new(44)],
                ColumnSpacing = 4, MinimumHeightRequest = 70
            };
            row.Add(target);
            row.Add(heart, 1);
            var card = Ui.Card(row, 8);
            UI.Tap(target, "ExerciseDetail", () => target.BindingContext is CatalogItem item
                ? select(item.Exercise) : Task.CompletedTask, card);
            target.BindingContextChanged += (_, _) =>
            {
                if (target.BindingContext is not CatalogItem item)
                    return;
                details.Text = item.Exercise.Muscle;
                if (item.Availability != Availability.Available)
                    details.Text += " · " + Texts.Get(item.Availability.ToString());
                thumbnail.Content = ReferenceArtView.ExerciseArt(item.Exercise.Name) is { } art
                    ? new ReferenceArtView(art) : Ui.Icon("Training", 38, "Muted");
                SemanticProperties.SetDescription(target, $"{item.Exercise.Name}, {details.Text}");
                SemanticProperties.SetDescription(heart, Texts.Get(item.Favorite ? "RemoveFavorite" : "AddFavorite"));
                if (heart is Border { Content: Microsoft.Maui.Controls.Shapes.Path heartIcon })
                    heartIcon.SetDynamicResource(Microsoft.Maui.Controls.Shapes.Shape.StrokeProperty, item.Favorite ? "Accent" : "Text");
            };
            return card;
        });
        list.RemainingItemsThresholdReached += async (_, _) => await LoadAsync(reset: false);
        search.SearchButtonPressed += async (_, _) =>
        {
            filters.Search = search.Text ?? "";
            search.Unfocus();
            await LoadAsync(reset: true);
        };
        list.Loaded += async (_, _) =>
        {
            if (firstPage is null && items.Count == 0)
                await LoadAsync(reset: true);
        };
        list.Unloaded += (_, _) => activeQuery?.Cancel();
        return new FeatureContent(list, Header: header, Status: state);

        void UpdateFavoriteFilter()
        {
            favorite!.Text = filters.FavoritesOnly ? "♥ Obľúbené" : "♡ Obľúbené";
            favorite.SetDynamicResource(Button.TextColorProperty, filters.FavoritesOnly ? "Accent" : "Text");
            SemanticProperties.SetDescription(favorite, filters.FavoritesOnly ? "Obľúbené, zapnuté" : "Obľúbené");
        }

        async Task LoadAsync(bool reset)
        {
            if (epoch != _generation || !list.IsLoaded || (!reset && (activeQuery is not null || itemsEnded)))
                return;

            activeQuery?.Cancel();
            using var request = new CancellationTokenSource();
            activeQuery = request;
            if (reset)
            {
                list.ItemsSource = null;
                items = [];
                itemsEnded = false;
            }
            state.IsVisible = items.Count == 0;
            retry!.IsVisible = false;
            status.Text = Texts.Get("Loading");
            try
            {
                var result = await catalog.SearchExercisesAsync(ExerciseQuery(gymId, filters, items.Count), request.Token);
                if (request.IsCancellationRequested || epoch != _generation || _gym?.Id != gymId)
                    return;
                if (reset || list.ItemsSource is null)
                {
                    items = new System.Collections.ObjectModel.ObservableCollection<CatalogItem>(result);
                    list.ItemsSource = items;
                }
                else
                {
                    foreach (var item in result)
                        items.Add(item);
                }
                itemsEnded = result.Length < CatalogPageSize;
                status.Text = Texts.Get("NoExercises");
                state.IsVisible = items.Count == 0;
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!request.IsCancellationRequested && epoch == _generation)
                {
                    status.Text = Texts.Error(error);
                    retry.IsVisible = true;
                    state.IsVisible = true;
                }
            }
            finally
            {
                if (ReferenceEquals(activeQuery, request)) activeQuery = null;
            }
        }
    }

    private static CollectionView CatalogViewport() => new()
    {
        SelectionMode = SelectionMode.None,
        ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
        Margin = new Thickness(20, 0),
        ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 }
    };


    private FeaturePage ExercisePage(Guid exerciseId, bool tabs = true, Guid? preferredOption = null)
    {
        FeaturePage? page = null;
        var segment = 0;
        Guid? optionId = preferredOption;
        page = Page("ExerciseDetail", async ct =>
        {
            var detail = await catalog.GetExerciseAsync(Gym.Id, exerciseId, ct);
            var exercise = detail.Exercise;
            var stack = Ui.Stack(Ui.Label(exercise.Name, 29, true), Ui.Label(exercise.Muscle, muted: true),
                UI.Button(detail.Favorite ? "RemoveFavorite" : "AddFavorite", async () =>
                {
                    await catalog.SetExerciseFavoriteAsync(Gym.Id, exerciseId, !detail.Favorite); await page!.ReloadAsync();
                }));
            stack.Add(UI.Segments(Segment("Instructions", 0), Segment("Progress", 1), Segment("History", 2)));
            if (segment == 0)
            {
                stack.Add(await ExerciseInstructionsAsync(exercise, ct));
                foreach (var option in detail.Options.OrderByDescending(option => option.Id == preferredOption))
                    stack.Add(Ui.Card(Ui.Stack(Ui.Label(OptionName(option), 16, true),
                        Ui.Label(option.Availability.ToString(), muted: true))));
                if (detail.Options.Length == 0) stack.Add(Ui.Label("Missing", muted: true));
            }
            else
            {
                var history = await workouts.GetHistoryAsync(new(Session.Person.Id, ExerciseId: exerciseId), ct);
                var options = history.SelectMany(w => w.Sets).Where(s => s.Option.ExerciseId == exerciseId)
                    .Select(s => s.Option).DistinctBy(o => o.OptionId).ToArray();
                if (options.Length > 0)
                {
                    var picked = Math.Max(0, Array.FindIndex(options, o => o.OptionId == optionId));
                    optionId = options[picked].OptionId;
                    var picker = Ui.Picker("Equipment", options, OptionName, picked);
                    picker.SelectedIndexChanged += async (_, _) =>
                    {
                        if (picker.SelectedIndex < 0) return;
                        optionId = options[picker.SelectedIndex].OptionId;
                        await page!.ReloadAsync();
                    };
                    stack.Add(picker);
                    if (segment == 1)
                        stack.Add(ProgressPanel(history, options[picked]));
                    else
                        foreach (var workout in history.Where(w => w.Sets.Any(s => s.Option.OptionId == optionId)))
                            stack.Add(WorkoutCard(workout, optionId));
                }
                else stack.Add(Ui.Label("NoHistory", muted: true));
            }

            if (Rules.CanManage(Gym.Permissions, Permission.CatalogManage))
                stack.Add(UI.Button("Compatibility", () => PushAsync(CompatibilityPage(exerciseId))));
            return stack;
        }, tabs: tabs);
        return page;

        Button Segment(string key, int value) => UI.Button(key, async () => { segment = value; await page!.ReloadAsync(); }, segment == value);
    }

    private async Task<View> ExerciseInstructionsAsync(Exercise exercise, CancellationToken ct)
    {
        var stack = Ui.Stack(Ui.Label("Instructions", 20, true));
        if (ReferenceArtView.ExerciseArt(exercise.Name) is { } art)
            stack.Add(Ui.Row(new ReferenceArtView(art) { HeightRequest = 145 },
                new ReferenceArtView(art.Replace("exercise-", "equipment-")) { HeightRequest = 145 }));
        foreach (var step in exercise.Steps)
            stack.Add(Ui.Label(step));
        if (exercise.MediaKey is { } key)
        {
            var resolved = await media.ResolveAsync(key, ct);
            if (resolved is not null) stack.Insert(1, new ExerciseMediaView(resolved));
        }
        return Ui.Card(stack);
    }

    private FeaturePage OptionPicker(Guid exerciseId, Func<OptionSnapshot, Task> selected, bool modal = false) =>
        Page("ChooseEquipment", async ct =>
        {
            var detail = await catalog.GetExerciseAsync(Gym.Id, exerciseId, ct);
            var stack = Ui.Stack(Ui.Label(detail.Exercise.Name, 26, true));
            stack.Add(UI.OutlineButton("Instructions", () => PushAsync(Page("Instructions", token => ExerciseInstructionsAsync(detail.Exercise, token)))));
            stack.Add(Ui.Label("Equipment", 21, true));
            var tiles = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 10, RowSpacing = 10 };
            var index = 0;
            foreach (var item in detail.Options)
            {
                var snapshot = Rules.Snapshot(item);
                var card = Ui.Stack(); card.Spacing = 8;
                if (ReferenceArtView.ExerciseArt(detail.Exercise.Name) is { } art)
                    card.Add(new ReferenceArtView(art.Replace("exercise-", "equipment-")) { HeightRequest = 100 });
                card.Add(Ui.Label(OptionName(item), 16, true));
                if (item.Availability == Availability.Available)
                    UI.Tap(card, "Select", () => selected(snapshot));
                else card.Add(Ui.Label(item.Availability.ToString(), 13, muted: true));
                if (index % 2 == 0) tiles.RowDefinitions.Add(new(GridLength.Auto));
                tiles.Add(Ui.Card(card, 10), index % 2, index / 2); index++;
            }
            stack.Add(tiles);
            if (detail.Options.Length == 0) stack.Add(Ui.Label("Missing", muted: true));
            return stack;
        });

    private FeaturePage EquipmentPage() => Page("Equipment", async ct =>
    {
        var list = await catalog.GetEquipmentAsync(Gym.Id, ct);
        var stack = Ui.Stack(Ui.Label("Equipment", 29, true));
        if (Rules.CanManage(Gym.Permissions, Permission.CatalogManage))
            stack.Add(UI.Button("AddEquipment", () => PushAsync(EquipmentEditPage(null)), true));
        foreach (var equipment in list)
        {
            stack.Add(Ui.Card(Ui.Stack(Ui.Label(equipment.Name, 19, true), Ui.Label(equipment.Kind, muted: true),
                UI.Button("OpenDetail", () => PushAsync(EquipmentDetailPage(equipment.Id))))));
        }
        if (list.Length == 0) stack.Add(Ui.Label("NoEquipment", muted: true));
        return stack;
    });

    private FeaturePage EquipmentDetailPage(Guid id) => Page("Equipment", async ct =>
    {
        var item = (await catalog.GetEquipmentAsync(Gym.Id, ct)).SingleOrDefault(e => e.Id == id)
            ?? throw new GymException(ErrorCode.NotFound, "EquipmentNotFound");
        var stack = Ui.Stack(Ui.Label(item.Name, 29, true), Ui.Card(Ui.Stack(
            Ui.Label(item.Kind, 18, true), Ui.Label(Texts.Get("Unit" + item.Unit)),
            Ui.Label(string.IsNullOrWhiteSpace(item.Settings) ? "NoSettings" : item.Settings, muted: true))));
        if (ReferenceArtView.ExerciseArt(item.Name) is { } art)
            stack.Insert(1, Ui.Card(new ReferenceArtView(art.Replace("exercise-", "equipment-")) { HeightRequest = 180 }, 0));
        stack.Add(Ui.Label("Exercises", 21, true));
        var exercises = await catalog.SearchExercisesAsync(new(Gym.Id, Scope: CatalogScope.Gym, Limit: 100), ct);
        var relevant = new List<CatalogItem>();
        foreach (var e in exercises.Where(e => e.Availability == Availability.Available))
        {
            var detail = await catalog.GetExerciseAsync(Gym.Id, e.Exercise.Id, ct);
            if (detail.Options.Any(o => o.Components.Any(c => c.Id == item.Id)))
                relevant.Add(e);
        }
        foreach (var e in relevant)
            stack.Add(Ui.Card(UI.MenuRow(e.Exercise.Name, "Training", () => PushAsync(ExercisePage(e.Exercise.Id))), 12));
        if (Rules.CanManage(Gym.Permissions, Permission.CatalogManage))
            stack.Add(UI.Button("EditEquipment", () => PushAsync(EquipmentEditPage(item))));
        return stack;
    }, tabs: true);

    private FeaturePage PersonalExercisePage() => StaticPage("OwnExercise", () =>
    {
        var name = Ui.Entry("Name");
        var instructions = Ui.Editor("Instructions");
        var muscle = Ui.Entry("Muscles");
        var schemes = Enum.GetValues<MeasurementScheme>();
        var scheme = Ui.Picker("Measurement", schemes, item => Texts.Get(item.ToString()), 1);
        return Ui.Stack(Ui.Label("OwnExercise", 29, true), Ui.Card(Ui.Stack(name, muscle, scheme, instructions,
            UI.Button("Save", async () =>
            {
                var result = await catalog.CreatePersonalExerciseAsync(Gym.Id, name.Text ?? "", instructions.Text ?? "",
                    muscle.Text ?? "", schemes[scheme.SelectedIndex]);
                await BackAsync();
                await PushAsync(ExercisePage(result.Id));
            }, true))));
    });

    private FeaturePage EquipmentEditPage(Equipment? equipment) => StaticPage("EditEquipment", () =>
    {
        var name = Ui.Entry("Name", equipment?.Name);
        var type = Ui.Entry("EquipmentType", equipment?.Kind);
        var settings = Ui.Editor("Settings", equipment?.Settings);
        var units = Enum.GetValues<LoadUnit>();
        var unit = Ui.Picker("Unit", units, value => Texts.Get("Unit" + value), (int)(equipment?.Unit ?? LoadUnit.Kg));
        return Ui.Stack(Ui.Label("Equipment", 27, true), Ui.Card(Ui.Stack(name, type, unit, settings,
            UI.Button("Save", () => SaveAsync(false), true),
            equipment is null ? new ContentView() : UI.Button("Archive", async () =>
            {
                if (await UI.ConfirmAsync("Archive", "ArchiveEquipmentQuestion"))
                    await SaveAsync(true);
            }))));
        async Task SaveAsync(bool archive)
        {
            await catalogAdmin.SaveEquipmentAsync(new(equipment?.Id, Gym.Id, name.Text ?? "", type.Text ?? "",
                units[unit.SelectedIndex], settings.Text ?? "", archive, equipment?.Version ?? 0));
            await BackAsync();
        }
    });

    private FeaturePage CompatibilityPage(Guid exerciseId) => Page("Compatibility", async ct =>
    {
        var detail = await catalog.GetExerciseAsync(Gym.Id, exerciseId, ct);
        var all = await catalog.GetEquipmentAsync(Gym.Id, ct);
        var checks = new List<(Equipment Item, CheckBox Selected)>();
        var stack = Ui.Stack(Ui.Label(detail.Exercise.Name, 25, true));
        foreach (var equipment in all)
        {
            var check = new CheckBox();
            SemanticProperties.SetDescription(check, equipment.Name);
            checks.Add((equipment, check));
            stack.Add(Ui.Row(Ui.Label(equipment.Name), check));
        }
        stack.Add(UI.Button("ConfirmCompatibility", async () =>
        {
            await catalogAdmin.SaveCompatibilityAsync(Gym.Id, exerciseId, checks.Where(c => c.Selected.IsChecked)
                .Select(c => c.Item.Id).ToArray(), true);
            await BackAsync();
        }, true));
        stack.Add(Ui.Row(UI.Button("GymSelect", async () =>
        {
            await catalogAdmin.SetGymSelectionAsync(Gym.Id, exerciseId, true); await BackAsync();
        }), UI.Button("GymUnselect", async () =>
        {
            await catalogAdmin.SetGymSelectionAsync(Gym.Id, exerciseId, false); await BackAsync();
        })));
        return stack;
    });

    private static string OptionName(ExecutionOption item) =>
        string.IsNullOrEmpty(item.EquipmentName) ? Texts.Get("NoEquipmentNeeded") : item.EquipmentName;
    private static string OptionName(OptionSnapshot item) =>
        string.IsNullOrEmpty(item.Equipment) ? Texts.Get("NoEquipmentNeeded") : item.Equipment;

    private sealed class CatalogFilters
    {
        public string Search { get; set; } = "";
        public bool FavoritesOnly { get; set; }
        public CatalogSelection Selection { get; set; } = new();
        public bool Descending { get; set; }
    }

}
