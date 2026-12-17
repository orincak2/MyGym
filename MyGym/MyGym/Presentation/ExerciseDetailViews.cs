using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private static string EquipmentPreference(Guid owner, Guid gym, Guid exercise) =>
        $"mygym.machine.{owner:N}.{gym:N}.{exercise:N}";

    private static Guid? SavedEquipment(Guid owner, Guid gym, Guid exercise) =>
        Guid.TryParse(Preferences.Default.Get(EquipmentPreference(owner, gym, exercise), ""), out var id) ? id : null;

    private FeaturePage ExercisePage(Guid exerciseId, bool tabs = true, Guid? preferredOption = null)
    {
        FeaturePage page = null!;
        var tab = 0;
        Guid? historyFilter = null;
        page = LayoutPage("ExerciseDetail", Build, tabs);
        return page;

        async Task<FeatureContent> Build(CancellationToken ct)
        {
            var owner = Session.Person.Id;
            var gym = Gym;
            var detail = await catalog.GetExerciseAsync(gym.Id, exerciseId, ct);
            var exercise = detail.Exercise;
            var options = detail.Options.Where(o => o.Availability == Availability.Available && o.GymId == gym.Id).ToArray();
            var linked = ExerciseGuide.Select(options, preferredOption, SavedEquipment(owner, gym.Id, exercise.Id));
            var machines = options.Where(o => o.Components.Length > 0).ToArray();
            var showMachine = _gym is not null && machines.Length > 0;
            var favorite = detail.Favorite;
            View heart = null!;
            heart = UI.GlassIconButton("Heart", favorite ? "RemoveFavorite" : "AddFavorite", async () =>
            {
                await catalog.SetExerciseFavoriteAsync(gym.Id, exercise.Id, !favorite);
                favorite = !favorite;
                SetCatalogIcon(heart, favorite, true);
                SemanticProperties.SetDescription(heart, Texts.Get(favorite ? "RemoveFavorite" : "AddFavorite"));
            }, 17);
            SetCatalogIcon(heart, favorite, true);

            var machine = new ContentView { IsVisible = showMachine };
            var settings = new ContentView();
            var guide = Ui.Stack(settings, await ExerciseInstructionsAsync(exercise, ct));
            guide.Spacing = 11;
            if (Rules.CanManage(gym.Permissions, Permission.CatalogManage))
                guide.Add(UI.Button("Compatibility", () => PushAsync(CompatibilityPage(exercise.Id))));
            if (options.Length == 0 && exercise.OwnerId is null)
                guide.Insert(0, Ui.Label("V tomto fitku chýba overené vybavenie na tento cvik.", 14, muted: true));

            Workout[]? history = null;
            Task<Workout[]>? reading = null;
            var body = new ContentView();
            var main = UI.PillSegments(["Instructions", "Progress", "History"], tab, SelectTab);
            var layout = Ui.Stack(machine, main, body);
            layout.Spacing = 11;
            RenderEquipment();
            if (tab == 0) body.Content = guide;
            else await SelectTab(tab);

            return new FeatureContent(FeaturePage.Scroll(layout), HeaderAction: heart, Title: exercise.Name,
                HeaderSubtitle: ExerciseGuide.Subtitle(exercise), ScrollBehindHeader: true);

            void RenderEquipment()
            {
                if (showMachine)
                    machine.Content = MachineCard(exercise, linked, gym.Name, () =>
                        PickMachine(page, exercise, owner, gym.Name, machines, linked, next =>
                        {
                            linked = next;
                            preferredOption = next?.Id ?? Guid.Empty;
                            Preferences.Default.Set(EquipmentPreference(owner, gym.Id, exerciseId), preferredOption.Value.ToString("N"));
                            RenderEquipment();
                            if (tab == 1 && history is not null) RenderHistory();
                        }));
                settings.Content = ExerciseSettings(page, owner, exercise, linked, gym.Name);
            }

            async Task SelectTab(int index)
            {
                tab = index;
                if (tab == 0)
                {
                    body.Content = guide;
                    return;
                }
                if (history is null)
                {
                    body.Content = Ui.Label("Loading", 14, muted: true);
                    var request = reading ??= ReadHistory();
                    try { history = await request; }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        if (reading == request) reading = null;
                        if (tab == index)
                            body.Content = Ui.Stack(Ui.Label(Texts.Error(ex)), UI.Button("Retry", () => SelectTab(index)));
                        return;
                    }
                }
                if (tab == index) RenderHistory();
            }

            async Task<Workout[]> ReadHistory()
            {
                var results = new List<Workout>();
                var seen = new HashSet<Guid>();
                for (var offset = 0; ; offset += 100)
                {
                    var batch = await workouts.GetHistoryAsync(new(owner, ExerciseId: exerciseId, Offset: offset, Limit: 100));
                    if (Session.Person.Id != owner || _gym?.Id != gym.Id) throw new OperationCanceledException();
                    var count = results.Count;
                    results.AddRange(batch.Where(w => seen.Add(w.Id)));
                    if (batch.Length < 100 || results.Count == count) return results.ToArray();
                }
            }

            void RenderHistory()
            {
                var records = history!;
                body.Content = tab == 1
                    ? ExerciseProgress(owner, exercise, linked, records)
                    : ExerciseHistory(page, exercise, records, historyFilter, id =>
                    {
                        historyFilter = id;
                        RenderHistory();
                    });
            }
        }
    }

    private static Image MachinePhoto(Exercise exercise, ExecutionOption option, double size)
    {
        var path = option.Components.Select(c => EquipmentImagePath(c.ImageKey)).FirstOrDefault(p => p is not null);
        return new Image
        {
            Source = path is not null ? FilterPhotoSource(path) : PlanEditor.PhotoSource(exercise.Id) ?? FilterPhotoSource(null),
            Aspect = Aspect.AspectFit, HeightRequest = size, WidthRequest = size * 1.16,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center
        };
    }

    private View MachineCard(Exercise exercise, ExecutionOption? option, string gymName, Func<Task> show)
    {
        var linked = option is { Components.Length: > 0 };
        var caption = linked ? OptionName(option!) : "Pripojiť vybavenie";
        var title = Ui.Label(caption, 18, true);
        title.VerticalOptions = LayoutOptions.Center;
        var heading = new Grid { ColumnDefinitions = [new(GridLength.Star), new(14)], ColumnSpacing = 6,
            HorizontalOptions = LayoutOptions.Start };
        heading.Add(title);
        if (linked) heading.Add(Ui.Icon("Down", 10), 1);
        var text = Ui.Stack(Ui.Label(gymName, 14, muted: true), heading);
        text.Margin = new Thickness(16, 11, 0, 11);
        text.VerticalOptions = LayoutOptions.Center;
        text.Spacing = 1;
        if (linked)
        {
            var action = Ui.Label("Zmeniť stroj", 14);
            action.SetDynamicResource(Label.TextColorProperty, "PlanLink");
            text.Add(action);
        }
        var grid = new Grid { MinimumHeightRequest = linked ? 92 : 72,
            ColumnDefinitions = [new(GridLength.Star), new(linked ? 107 : 56)], ColumnSpacing = 5 };
        grid.Add(text);
        grid.Add(linked ? MachinePhoto(exercise, option!, 89) : Ui.Icon("Add", 17, "PlanLink"), 1);
        return UI.Tap(Ui.Card(grid, 0, outlined: false), $"{gymName}, {caption}" + (linked ? ", Zmeniť stroj" : ""), show);
    }

    private Task PickMachine(FeaturePage page, Exercise exercise, Guid owner, string gymName,
        ExecutionOption[] options, ExecutionOption? selected, Action<ExecutionOption?> select)
    {
        var stack = Ui.Stack(Ui.Label(gymName, 14, muted: true));
        stack.Spacing = 10;
        foreach (var item in options)
        {
            var row = new Grid { ColumnDefinitions = [new(56), new(GridLength.Star), new(24)], ColumnSpacing = 10,
                Padding = new Thickness(10, 8) };
            row.Add(MachinePhoto(exercise, item, 48));
            var title = Ui.Stack(Ui.Label(OptionName(item), 16, true));
            title.VerticalOptions = LayoutOptions.Center;
            title.Spacing = 2;
            if (item.Id == selected?.Id) row.Add(Ui.Icon("Check", 16, "PlanLink"), 2);
            row.Add(title, 1);
            stack.Add(UI.Tap(FilterTile(row, "Raised"), OptionName(item), () => Choose(item)));
            if (ExerciseGuide.Settings(exercise, item).Length != 0)
                title.Loaded += async (_, _) =>
                {
                    try
                    {
                        var note = await workouts.GetExerciseNoteAsync(owner, exercise.Id, item.Id);
                        if (!title.IsLoaded || string.IsNullOrEmpty(note) || title.Children.Count != 1) return;
                        var draft = new ExerciseNoteDraft(note, exercise.Scheme);
                        var line = string.Join(" · ", draft.Shortcuts.Where(n => draft.Value(n).Length > 0)
                            .Select(n => $"{n} {draft.Value(n)}"));
                        if (line.Length > 0) title.Add(Ui.Label(line, 13, muted: true));
                    }
                    catch (Exception error) { System.Diagnostics.Debug.WriteLine(error.Message); }
                };
        }
        if (selected is { Components.Length: > 0 })
            stack.Add(UI.TextButton("Odpojiť vybavenie", () => Choose(null), "PlanLink"));
        page.ShowSheet(Ui.Label(selected is { Components.Length: > 0 } ? "Zmeniť stroj" : "Pripojiť vybavenie", 20, true),
            stack, style: SheetStyle.PlanActions);
        return Task.CompletedTask;

        Task Choose(ExecutionOption? option)
        {
            page.DismissSheet(false);
            select(option);
            return Task.CompletedTask;
        }
    }
}
