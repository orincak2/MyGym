using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private FeaturePage OptionPicker(Guid exerciseId, Func<OptionSnapshot, Task> selected, bool modal = false) =>
        Page("ChooseEquipment", async ct =>
        {
            var detail = await catalog.GetExerciseAsync(Gym.Id, exerciseId, ct);
            var stack = Ui.Stack(Ui.Label(detail.Exercise.Name, 26, true));
            stack.Add(UI.OutlineButton("Instructions", () => PushAsync(Page("Instructions", token => ExerciseInstructionsAsync(detail.Exercise, token)))));
            stack.Add(Ui.Label("Equipment", 21, true));
            var tiles = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 10, RowSpacing = 10 };
            var index = 0;
            var linked = SavedEquipment(Session.Person.Id, Gym.Id, exerciseId);
            foreach (var item in detail.Options.OrderByDescending(option => option.Id == linked))
            {
                var snapshot = Rules.Snapshot(item);
                var card = Ui.Stack(); card.Spacing = 8;
                if (ReferenceArtView.ExerciseArt(detail.Exercise.Name) is { } art)
                    card.Add(new ReferenceArtView(art.Replace("exercise-", "equipment-")) { HeightRequest = 100 });
                card.Add(Ui.Label(OptionName(item), 16, true));
                if (item.Id == linked && item.Availability == Availability.Available)
                    card.Add(Ui.Label("Pripojené vybavenie", 13, muted: true));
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
        var relevant = await CatalogBrowser.ReadPagesAsync(catalog, new(Gym.Id, Scope: CatalogScope.All,
            Availability: Availability.Available, EquipmentId: item.Id), ct);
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
        public string EquipmentSearch { get; set; } = "";
        public int FirstExercise { get; set; }
        public int FirstEquipment { get; set; }
        public bool RecentExpanded { get; set; } = true;
        public bool FavoritesOnly { get; set; }
        public CatalogSelection Selection { get; set; } = new();
        public bool Descending { get; set; }
    }

}
