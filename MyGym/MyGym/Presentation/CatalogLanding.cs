using System.Collections.Specialized;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private CatalogFilters _browseFilters = new();
    private bool _catalogShowsEquipment;

    // Keep the native adapter and its recycled cells across a filter/search change.
    private sealed class CatalogRows : System.Collections.ObjectModel.ObservableCollection<object>
    {
        internal int Revision { get; private set; }

        internal void Replace(List<object> next)
        {
            Revision++;
#if ANDROID
            // A full reset discards the recycler's visible controls. Update the overlapping
            // range in place, then report a single insertion/removal for the remaining rows.
            int shared = Math.Min(Count, next.Count);
            var old = Items.Take(shared).ToArray();
            for (int i = 0; i < shared; i++) Items[i] = next[i];
            if (shared > 0) OnCollectionChanged(new(NotifyCollectionChangedAction.Replace,
                next.GetRange(0, shared), old, 0));
            if (Count > shared)
            {
                var removed = Items.Skip(shared).ToArray();
                while (Count > shared) Items.RemoveAt(Count - 1);
                OnCollectionChanged(new(NotifyCollectionChangedAction.Remove, removed, shared));
            }
            else if (next.Count > shared)
            {
                var added = next.GetRange(shared, next.Count - shared);
                foreach (var item in added) Items.Add(item);
                OnCollectionChanged(new(NotifyCollectionChangedAction.Add, added, shared));
            }
#else
            Items.Clear();
            foreach (var item in next) Items.Add(item);
            OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));
#endif
            OnPropertyChanged(new(nameof(Count)));
            OnPropertyChanged(new("Item[]"));
        }
    }

    private Task<FeatureContent> CatalogLandingAsync(CancellationToken ct) =>
        BuildCatalogAsync(_browseFilters, exercise => PushAsync(ExercisePage(exercise.Id)), ct);

    private FeaturePage ExercisePicker(string title, Func<OptionSnapshot, Task> selected, bool modal = false,
        IReadOnlySet<Guid>? excluded = null)
    {
        var filters = new CatalogFilters();
        return LayoutPage(title, ct => BuildCatalogAsync(filters,
            exercise => PushAsync(OptionPicker(exercise.Id, selected, modal)), ct, picker: true, excluded));
    }

    private async Task<FeatureContent> BuildCatalogAsync(CatalogFilters filters, Func<Exercise, Task> select,
        CancellationToken ct, bool picker = false, IReadOnlySet<Guid>? excluded = null)
    {
        var gymId = Gym.Id;
        var epoch = _generation;
        var load = CatalogBrowser.LoadAsync(catalog, gymId, excluded, ct);
        var history = CatalogHistoryAsync(Session.Person.Id, gymId, ct);
        await Task.WhenAll(load, history);
        ct.ThrowIfCancellationRequested();

        var browser = await load;
        var workouts = await history;
        var all = browser.Filter("", false);
        var canSwitch = !picker && _gym?.Id == gymId;
        var equipment = canSwitch && _catalogShowsEquipment;
        var source = new CatalogRows();
        var list = new CollectionView
        {
            SelectionMode = SelectionMode.None,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset
        };
        var index = new CatalogAlphabet(position => list.ScrollTo(position, position: ScrollToPosition.Start, animate: false));
        var search = Ui.Entry("SearchExercise", filters.Search);
        var equipmentSearch = Ui.Entry("Hľadať vybavenie", filters.EquipmentSearch);
        var exerciseField = CatalogSearch(search);
        var equipmentField = CatalogSearch(equipmentSearch);
        var groups = new HorizontalStackLayout { Spacing = 7, Padding = new Thickness(20, 0) };
        var quick = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal, Content = groups,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never, SafeAreaEdges = SafeAreaEdges.None
        };
        var actions = new HorizontalStackLayout { Spacing = 6 };
        View favorite = null!, filter = null!;
        Action? showFilters = null;
        favorite = UI.GlassIconButton("Heart", "Obľúbené", ToggleFavorites, 17);
        filter = UI.GlassIconButton("Filter", "Filters", OpenFilters, 18);
        favorite.MinimumHeightRequest = filter.MinimumHeightRequest = 44;
        actions.Add(favorite);
        actions.Add(filter);
        var header = new VerticalStackLayout { Spacing = 11, Margin = new Thickness(0, picker ? 0 : 12, 0, 7) };
        if (!picker)
        {
            var title = Ui.Label("Catalog", 31, true);
            title.VerticalOptions = LayoutOptions.Center;
            SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
            var heading = new Grid { Margin = new Thickness(20, 0), ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
            heading.Add(title);
            heading.Add(actions, 1);
            header.Add(heading);
        }
        if (canSwitch)
        {
            var tabs = UI.PillSegments("Exercises", "Equipment", equipment, Switch, accentSelection: true);
            tabs.Margin = new Thickness(20, 0);
            header.Add(tabs);
        }
        header.Add(exerciseField);
        header.Add(equipmentField);
        header.Add(quick);

        list.ItemTemplate = new CatalogTemplates(
            new(() => CatalogExerciseCard(select, FavoriteAsync)),
            new(() => CatalogRecents(filters, select, FavoriteAsync)),
            new(() => CatalogEquipmentRow(all)),
            new(() => CatalogEnd(picker)));
        list.ItemsSource = source;
#if ANDROID
        list.HandlerChanged += (_, _) =>
        {
            if (list.Handler?.PlatformView is AndroidX.RecyclerView.Widget.RecyclerView native)
                native.SetItemAnimator(null);
        };
#endif
        list.Scrolled += (_, args) =>
        {
            if (args.FirstVisibleItemIndex < 0 || !list.IsLoaded) return;
            if (equipment) filters.FirstEquipment = args.FirstVisibleItemIndex;
            else
            {
                filters.FirstExercise = args.FirstVisibleItemIndex;
                index.Highlight(filters.FirstExercise);
            }
        };
        search.TextChanged += (_, e) =>
        {
            filters.Search = e.NewTextValue ?? "";
            Render();
        };
        equipmentSearch.TextChanged += (_, e) =>
        {
            filters.EquipmentSearch = e.NewTextValue ?? "";
            Render();
        };
        Render(reset: false);
        return new FeatureContent(list, Header: header, HeaderAction: picker ? actions : null,
            Overlay: index, PrepareOnIdle: PrepareFilters);

        Task Switch(bool next)
        {
            if (next != equipment)
            {
                search.Unfocus();
                equipmentSearch.Unfocus();
                equipment = _catalogShowsEquipment = next;
                Render(reset: false);
            }
            return Task.CompletedTask;
        }

        Task ToggleFavorites()
        {
            filters.FavoritesOnly = !filters.FavoritesOnly;
            Render();
            return Task.CompletedTask;
        }

        void PrepareFilters(FeaturePage page)
        {
            if (_generation != epoch || !list.IsLoaded || equipment) return;
            showFilters ??= CreateCatalogFilters(page, filter, () => browser.Filter(filters.Search, filters.FavoritesOnly),
                filters, () => Render());
        }

        Task OpenFilters()
        {
            if (Foreground() is FeaturePage { HasPanel: false } page && _generation == epoch && list.IsLoaded)
            {
                search.Unfocus();
                PrepareFilters(page);
                showFilters?.Invoke();
            }
            return Task.CompletedTask;
        }

        async Task FavoriteAsync(CatalogItem item)
        {
            if (epoch != _generation || _gym?.Id != gymId || !list.IsLoaded) return;
            await catalog.SetExerciseFavoriteAsync(gymId, item.Exercise.Id, !item.Favorite);
            if (epoch != _generation || _gym?.Id != gymId || !list.IsLoaded) return;
            browser.SetFavorite(item.Exercise.Id, !item.Favorite);
            Render(reset: false);
        }

        void Render(bool reset = true)
        {
            exerciseField.IsVisible = quick.IsVisible = actions.IsVisible = !equipment;
            equipmentField.IsVisible = equipment;
            var rows = new List<object>();
            if (equipment)
            {
                foreach (var item in all.Equipment.Where(e => CatalogBrowser.Matches(e.Name, filters.EquipmentSearch)))
                    rows.Add(new EquipmentLine(item, all.Count(new(Cardio: null, EquipmentId: item.Id))));
                if (rows.Count == 0) rows.Add(new CatalogMessage("NoEquipment", false));
                index.IsVisible = false;
            }
            else
            {
                var data = browser.Filter(filters.Search, filters.FavoritesOnly);
                var selection = filters.Selection;
                SetCatalogIcon(favorite, filters.FavoritesOnly, true);
                SetCatalogIcon(filter, selection != new CatalogSelection() || filters.Descending, false);
                SemanticProperties.SetDescription(favorite, filters.FavoritesOnly ? "Obľúbené, zapnuté" : "Obľúbené");
                DrawGroups(selection);
                var results = browser.Results(data, selection, filters.Descending);
                var recent = CatalogBrowser.Recent(results, workouts);
                var indexed = results.Length > 5 && results[0].Letter != results[^1].Letter;
                if (recent.Length > 0 && results.Length > 1) rows.Add(new RecentLine(recent, indexed));
                var letters = new List<(string Letter, int Position)>();
                foreach (var result in results)
                {
                    var first = letters.Count == 0 || letters[^1].Letter != result.Letter;
                    if (first) letters.Add((result.Letter, rows.Count));
                    var details = result.Description;
                    if (result.Item.Availability != Availability.Available)
                        details += " · " + Texts.Get(result.Item.Availability.ToString());
                    rows.Add(new ExerciseLine(result.Item, details, first ? result.Letter : null,
                        first && letters.Count == 1 ? FilterCount(results.Length) : null, indexed));
                }
                if (!picker || results.Length == 0)
                    rows.Add(new CatalogMessage(results.Length == 0 ? "NoExercises" : null, !picker, indexed));
                index.Update(indexed ? letters : []);
            }

            var target = reset ? 0 : Math.Clamp(equipment ? filters.FirstEquipment : filters.FirstExercise, 0, Math.Max(0, rows.Count - 1));
            if (equipment) filters.FirstEquipment = target;
            else filters.FirstExercise = target;
            source.Replace(rows);
            var revision = source.Revision;
            if (list.IsLoaded)
            {
#if ANDROID
                if (target == 0 && list.Handler?.PlatformView is Android.Views.View native &&
                    !native.CanScrollVertically(-1)) return;
#endif
                list.Dispatcher.Dispatch(Scroll);
            }
            else if (target > 0) list.Loaded += Restore;

            void Restore(object? sender, EventArgs args)
            {
                list.Loaded -= Restore;
                list.Dispatcher.Dispatch(Scroll);
            }
            void Scroll()
            {
                if (!list.IsLoaded || source.Revision != revision || rows.Count == 0) return;
                list.ScrollTo(target, position: ScrollToPosition.Start, animate: false);
                if (!equipment) index.Highlight(target);
            }
        }

        void DrawGroups(CatalogSelection selection)
        {
            var cardio = selection.Cardio == true;
            var available = all.Rows.Where(r => r.Cardio == cardio).Select(r => r.Group)
                .Where(group => !string.IsNullOrWhiteSpace(group)).ToHashSet();
            string[] order = cardio ? [.. ActivityPhotos.Keys] :
                ["Hrudník", "Chrbát", "Nohy", "Ramená", "Ruky", "Brucho", "Krk"];
            var names = order.Concat(available).Where(available.Contains).Distinct().Prepend("Všetky").ToArray();
            if (!groups.Children.OfType<Button>().Select(b => b.Text).SequenceEqual(names))
            {
                groups.Clear();
                foreach (var name in names)
                {
                    var choice = name == "Všetky" ? null : name;
                    var chip = UI.Button(name, () =>
                    {
                        if (choice == filters.Selection.Group && filters.Selection.Focus is null) return Task.CompletedTask;
                        filters.Selection = all.Reconcile(filters.Selection with { Group = choice, Focus = null });
                        Render();
                        return Task.CompletedTask;
                    });
                    chip.RemoveDynamicResource(Button.CornerRadiusProperty);
                    chip.ClearValue(VisualElement.BackgroundColorProperty);
                    chip.CornerRadius = 19;
                    chip.MinimumHeightRequest = 37;
                    chip.MinimumWidthRequest = 56;
                    chip.BorderWidth = 0;
                    chip.FontSize = 13;
                    chip.Padding = new Thickness(14, 5);
                    groups.Add(chip);
                }
            }
            foreach (var chip in groups.Children.OfType<Button>())
            {
                bool active = chip.Text == (selection.Group ?? "Všetky");
                chip.SetDynamicResource(VisualElement.BackgroundColorProperty, active ? "Accent" : "Surface");
                chip.SetDynamicResource(Button.TextColorProperty, active ? "OnAccent" : "PlanUnit");
                SemanticProperties.SetHint(chip, active ? Texts.Get("SelectedSegment") : "");
            }
        }
    }

    private async Task<Workout[]> CatalogHistoryAsync(Guid owner, Guid gymId, CancellationToken ct)
    {
        try { return await workouts.GetHistoryAsync(new(owner, gymId, Limit: 20), ct); }
        catch (GymException error) when (error.Code == ErrorCode.Unavailable) { return []; }
        catch (HttpRequestException) { return []; }
    }

    private static View CatalogSearch(Entry search)
    {
        search.ReturnType = ReturnType.Search;
        search.Completed += (_, _) => search.Unfocus();
        search.FontSize = 15;
        search.BackgroundColor = Colors.Transparent;
        var row = new Grid { ColumnDefinitions = [new(20), new(GridLength.Star)], ColumnSpacing = 7,
            Padding = new Thickness(13, 0, 6, 0), MinimumHeightRequest = 44 };
        row.Add(Ui.Icon("Search", 16, "PlanUnit"));
        row.Add(search, 1);
        var field = FilterTile(row, "Surface", 15);
        field.Margin = new Thickness(20, 0);
        return field;
    }
}
