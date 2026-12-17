using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    // One edit session survives navigation to the catalogue and prescription pages.
    private sealed partial class PlanEditor(AppFlow app, IPlanService plans, IWorkoutService workouts,
        Guid owner, Plan? original, Page? detailPage)
    {
        private readonly List<PlanDay> days = original?.Document.Days.ToList() ?? [new(Guid.NewGuid(), "Deň A", [])];
        private readonly List<Action> readers = [];
        private string name = original?.Document.Name ?? "";
        private int day;
        private Guid? expanded = original?.Document.Days.FirstOrDefault()?.Items.FirstOrDefault()?.Id;
        private bool dirty;
        private FeaturePage page = null!;
        private VerticalStackLayout list = null!;
        private ScrollView scroll = null!;
        private double returnOffset;
        private Button save = null!;
        private Ui UI => app.UI;
        private PlanItem[] Items => days[day].Items;
        private PlanItem Item(Guid id) => (prescription?.Rows ?? Items).First(x => x.Id == id);
        private int DefaultRest(PlanItem item) => item.DefaultRestSeconds ?? Preferences.Default.Get("mygym.rest.seconds", 90);

        internal FeaturePage Open()
        {
            page = app.LayoutPage(original is null ? "CreatePlan" : "EditPlan", _ => Task.FromResult(Build()));
            return page;
        }

        private FeatureContent Build()
        {
            page.SetBackAction(() => dirty
                ? ConfirmChange("Zahodiť zmeny?", "Neuložené zmeny plánu sa stratia.", "Zahodiť", app.BackAsync)
                : app.BackAsync());
            PrepareList();
            save = UI.Button("Uložiť plán", SaveAsync, true);
            save.Margin = new Thickness(20, 4, 20, 14);
            save.HeightRequest = 50;
            var header = new HorizontalStackLayout { Spacing = 4 };
            header.Add(UI.AddButton("AddExercise", AddAsync));
            if (original is not null)
                header.Add(UI.GlassIconButton("Trash", "RemovePlan", ArchiveAsync, 17));
            Render();
            return new FeatureContent(scroll, Footer: save, HeaderAction: header, ScrollBehindHeader: true,
                ScrollBehindFooter: true);
        }

        private Task OpenDetail(FeaturePage detail)
        {
            returnOffset = scroll.ScrollY;
            return app.PushAsync(detail);
        }

        private void PrepareList()
        {
            list = new VerticalStackLayout { Spacing = 10 };
            scroll = FeaturePage.Scroll(list);
            scroll.Padding = new Thickness(20, 9, 20, 14);
            // A non-tab page rebuilds its scroll view on return. Restore only after
            // the new content has a measured height, including the fixed footer.
            var y = returnOffset;
            returnOffset = 0;
            if (y <= 0) return;
            var current = scroll;
            var content = list;
            content.SizeChanged += Restore;
            void Restore(object? sender, EventArgs args)
            {
                if (content.Height <= 0) return;
                content.SizeChanged -= Restore;
                current.Dispatcher.Dispatch(() =>
                {
                    if (current == scroll && current.IsLoaded && current.ScrollY < 1)
                        _ = UI.GuardAsync(() => current.ScrollToAsync(0, y, animated: false));
                });
            }
        }

        private void Read()
        {
            foreach (var read in readers) read();
        }

        private void Update(PlanItem item)
        {
            if (prescription is not null)
            {
                prescription.Update(item);
                dirty = true;
                return;
            }
            var index = Array.FindIndex(Items, x => x.Id == item.Id);
            // Do not write to the original plan's arrays.
            var changed = Items.ToArray();
            changed[index] = item;
            Replace(changed);
        }

        private void Replace(PlanItem[] items)
        {
            days[day] = days[day] with { Items = items };
            dirty = true;
        }

        private void Render()
        {
            CancelReorder();
            cards.Clear();
            readers.Clear();
            list.Clear();
            if (prescription is not null)
            {
                RenderPrescription(prescription);
                return;
            }
            var title = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 6 };
            var rename = new Grid { ColumnDefinitions = [new(GridLength.Star), new(28)], HorizontalOptions = LayoutOptions.Start };
            var label = Ui.Label(name.Length == 0 ? "PlanName" : name, 26, true);
            label.VerticalOptions = LayoutOptions.Center;
            label.LineBreakMode = LineBreakMode.TailTruncation;
            label.MaxLines = 1;
            rename.Add(label);
            rename.Add(Ui.Icon("Pencil", 15, "Muted"), 1);
            var count = Ui.Label(WorkoutCount(Items.Length, "ExerciseCountOne", "ExerciseCountFew", "ExercisesCount"), 14, muted: true);
            var heading = Ui.Stack(rename, count);
            heading.Spacing = -7;
            heading.VerticalOptions = LayoutOptions.Center;
            title.Add(UI.Tap(heading, "PlanName", RenameAsync));
            if (Groups().Count > 1)
            {
                var order = UI.TextButton(ordering ? "Hotovo" : "Upraviť poradie", () =>
                {
                    Read();
                    ordering = !ordering;
                    Render();
                    return Task.CompletedTask;
                }, "PlanLink");
                order.Padding = new Thickness(5, 0, 0, 0);
                order.FontSize = 14;
                order.VerticalOptions = LayoutOptions.Center;
                title.Add(order, 1);
            }
            else ordering = false;
            list.Add(title);
            if (days.Count > 1)
            {
                var picker = Ui.Picker("PlanDay", days, d => d.Name, day);
                picker.SelectedIndexChanged += (_, _) =>
                {
                    if (picker.SelectedIndex < 0 || picker.SelectedIndex == day) return;
                    _ = UI.GuardAsync(() =>
                    {
                        Read();
                        day = picker.SelectedIndex;
                        expanded = Items.FirstOrDefault()?.Id;
                        Render();
                        return Task.CompletedTask;
                    });
                };
                var dayName = Ui.Entry("DayName", days[day].Name);
                dayName.TextChanged += (_, _) => { days[day] = days[day] with { Name = dayName.Text ?? "" }; dirty = true; };
                list.Add(Ui.Row(picker, dayName));
            }
            foreach (var item in Items)
            {
                var card = ExerciseCard(item);
                cards.Add(item.Id, card);
                list.Add(card);
            }
            var add = AddLink("Pridať cvik", AddAsync, 16);
            add.HorizontalOptions = LayoutOptions.Center;
            SemanticProperties.SetDescription(add, Texts.Get("AddExercise"));
            list.Add(add);
            if (days.Count > 1)
                list.Add(UI.TextButton("RemoveDay", async () =>
                {
                    if (!await UI.ConfirmAsync("RemoveDay", days[day].Name)) return;
                    days.RemoveAt(day);
                    day = Math.Max(0, day - 1);
                    expanded = null;
                    dirty = true;
                    Render();
                }));
            save.IsEnabled = Items.Length > 0;
        }

        private async Task RenameAsync()
        {
            Read();
            var result = await UI.PromptAsync("PlanName", "", name);
            if (string.IsNullOrWhiteSpace(result) || result.Trim() == name) return;
            name = result.Trim();
            dirty = true;
            Render();
        }

        private async Task SaveAsync()
        {
            Read();
            if (string.IsNullOrWhiteSpace(name)) await RenameAsync();
            if (string.IsNullOrWhiteSpace(name)) return;
            var document = new PlanDocument(name.Trim(), [.. days]);
            Rules.ValidatePlan(document, false);
            var result = await plans.SavePlanAsync(new(original?.Id, original?.Version ?? 0, owner, document));
            dirty = false;
            await app.BackAsync();
            if (original is null) await app.PushAsync(app.PlanPage(owner, result.Id));
        }

        private async Task ArchiveAsync()
        {
            if (original is null || !await UI.ConfirmAsync("RemovePlan", "RemovePlanQuestion", "RemovePlan")) return;
            await app.NavigateAsync(async () =>
            {
                if (app.Foreground() != page) return;
                await plans.ArchivePlanAsync(original.Id, original.Version);
                var nav = page.Navigation;
                if (detailPage is not null && nav.NavigationStack.Contains(detailPage)) nav.RemovePage(detailPage);
                await nav.PopAsync();
            });
        }

        private Task AddAsync()
        {
            Read();
            return app.PushAsync(app.ExercisePicker("AddExercise", async option =>
            {
                var next = new PlanItem(Guid.NewGuid(), option, [new(SetKind.Work, option.DefaultSide)], [], null);
                Replace([.. Items, next]);
                ordering = false;
                expanded = next.Id;
                await app.BackAsync();
                await app.BackAsync();
            }, excluded: Items.Select(item => item.Option.ExerciseId).ToHashSet()));
        }

        private Task Toggle(Guid id)
        {
            if (drag is not null || ordering) return Task.CompletedTask;
            Read();
            expanded = expanded == id ? null : id;
            Render();
            return Task.CompletedTask;
        }

        private List<PlanItem[]> Groups() => Items.GroupBy(x => (x.Superset, Single: x.Superset is null ? x.Id : Guid.Empty))
            .Select(g => g.ToArray()).ToList();

        private Task Move(Guid src, Guid dst)
        {
            Read();
            var groups = Groups();
            var from = groups.FindIndex(g => g.Any(x => x.Id == src));
            var to = groups.FindIndex(g => g.Any(x => x.Id == dst));
            if (from >= 0 && to >= 0 && from != to)
            {
                var moving = groups[from];
                groups.RemoveAt(from);
                groups.Insert(to, moving);
                Replace(groups.SelectMany(g => g).ToArray());
                Render();
            }
            return Task.CompletedTask;
        }

    }
}
