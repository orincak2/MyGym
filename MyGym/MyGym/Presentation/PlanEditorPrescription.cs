using Microsoft.Maui.Controls.Shapes;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private ICatalogService ExerciseCatalogService => catalog;

    private sealed partial class PlanEditor
    {
        private PlanEditor? sourceEditor;
        private PlanPrescriptionDraft? prescription;
        private View? addAlternative;

        private Task ExerciseInfo(OptionSnapshot option)
        {
            if (drag is not null || ordering) return Task.CompletedTask;
            Read();
            // The exercise detail can change the private machine note.
            pins.Remove((option.ExerciseId, option.OptionId));
            return OpenDetail(app.ExercisePage(option.ExerciseId, tabs: false, preferredOption: option.OptionId));
        }

        private View AddLink(string title, Func<Task> click, double size = 14)
        {
            var label = Center(title, size, true, false);
            label.SetDynamicResource(Label.TextColorProperty, "PlanLink");
            var link = new HorizontalStackLayout { Spacing = 7, VerticalOptions = LayoutOptions.Center };
            link.Add(Ui.Icon("Add", 13, "PlanLink"));
            link.Add(label);
            return UI.Tap(link, title, click);
        }

        private View AlternativeLink(PlanItem item, PlanAlternative alternative)
        {
            var row = new Grid
            {
                ColumnDefinitions = [new(32), new(GridLength.Star), new(42)],
                ColumnSpacing = 9, Padding = new Thickness(10, 3, 5, 3), MinimumHeightRequest = 49
            };
            var swap = new Border
            {
                Content = Ui.Icon("Swap", 16, "PlanLink"), StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 16 }, WidthRequest = 32, HeightRequest = 32,
                VerticalOptions = LayoutOptions.Center
            };
            swap.SetDynamicResource(VisualElement.BackgroundColorProperty, "Selection");
            row.Add(swap);
            var text = Ui.Stack(Ui.Label("Alternatíva", 12, muted: true), Ui.Label(alternative.Option.Name, 15, true));
            text.Spacing = -4;
            text.VerticalOptions = LayoutOptions.Center;
            row.Add(text, 1);
            row.Add(Ui.Icon("Next", 12, "Muted"), 2);
            var link = new Border
            {
                Content = row, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 13 },
                Margin = new Thickness(10, 0, 10, 7)
            };
            link.SetDynamicResource(VisualElement.BackgroundColorProperty, "PlanAlternative");
            return UI.Tap(link, "Alternatíva · " + alternative.Option.Name,
                () => OpenPrescription(item.Id, alternative.Option.OptionId));
        }

        private Task OpenPrescription(Guid id, Guid alternative)
        {
            Read();
            var draft = new PlanPrescriptionDraft(Item(id));
            // Keep the draft and its input readers separate from the plan until Done.
            var child = new PlanEditor(app, plans, workouts, owner, null, null)
            {
                sourceEditor = this,
                prescription = draft,
                expanded = draft.Rows.First(r => r.Option.OptionId == alternative).Id
            };
            child.page = app.LayoutPage("Rozpis cviku", _ => Task.FromResult(child.BuildPrescription(draft)));
            return OpenDetail(child.page);
        }

        private FeatureContent BuildPrescription(PlanPrescriptionDraft draft)
        {
            page.SetBackAction(() => dirty
                ? ConfirmChange("Zahodiť zmeny?", "Rozpis zostane taký ako pred úpravou.", "Zahodiť", app.BackAsync)
                : app.BackAsync());
            PrepareList();
            addAlternative = UI.AddButton("AddAlternative", PickAlternative);
            save = UI.Button("Hotovo", async () =>
            {
                Read();
                if (dirty) sourceEditor!.Update(draft.Build());
                await app.BackAsync();
            }, true);
            save.Margin = new Thickness(20, 4, 20, 14);
            save.HeightRequest = 50;
            Render();
            return new FeatureContent(scroll, Footer: save, HeaderAction: addAlternative,
                ScrollBehindHeader: true, ScrollBehindFooter: true);
        }

        private void RenderPrescription(PlanPrescriptionDraft draft)
        {
            list.Add(ExerciseCard(draft.Main));
            var group = Ui.Entry("Skupina supersérie", draft.Main.Superset);
            group.BackgroundColor = Colors.Transparent;
            group.MinimumHeightRequest = 0;
            group.HorizontalTextAlignment = TextAlignment.Center;
            group.Placeholder = "–";
            var row = new Grid
            {
                ColumnDefinitions = [new(GridLength.Star), new(90)], ColumnSpacing = 12,
                Padding = new Thickness(12, 0), MinimumHeightRequest = 44
            };
            var title = Ui.Label("Skupina supersérie", 14, muted: true);
            title.VerticalOptions = LayoutOptions.Center;
            row.Add(title);
            row.Add(Field(group, 40), 1);
            group.TextChanged += (_, _) => dirty = true;
            readers.Add(() =>
            {
                var value = string.IsNullOrWhiteSpace(group.Text) ? null : group.Text.Trim();
                if (value != draft.Main.Superset) Update(draft.Main with { Superset = value });
            });
            list.Add(row);
            var heading = Ui.Label("Alternatívy", 19, true);
            heading.Margin = new Thickness(0, 9, 0, 0);
            list.Add(heading);
            foreach (var alt in draft.Rows.Skip(1))
                list.Add(ExerciseCard(alt));
            addAlternative!.IsVisible = draft.CanAdd;
            if (draft.CanAdd)
            {
                var add = AddLink("Pridať alternatívu", PickAlternative, 16);
                add.HorizontalOptions = LayoutOptions.Center;
                list.Add(add);
            }
        }

        private View RemoveAlternativeButton(PlanItem item)
        {
            var button = new Grid { WidthRequest = 44, Children = { Ui.Icon("Trash", 17, "PlanLink") } };
            return UI.Tap(button, "Odstrániť alternatívu", () =>
            {
                Read();
                return ConfirmChange("Odstrániť alternatívu?", item.Option.Name, "Odstrániť", () =>
                {
                    prescription!.Remove(item.Id);
                    dirty = true;
                    expanded = null;
                    Render();
                    return Task.CompletedTask;
                });
            });
        }

        private Task ClearAlternative(PlanItem item)
        {
            Read();
            return ConfirmChange("Vymazať série?", "Cvik zostane medzi alternatívami bez rozpisu.", "Vymazať", () =>
            {
                Update(Item(item.Id) with { Targets = [] });
                Render();
                return Task.CompletedTask;
            });
        }

        private Task PickAlternative()
        {
            Read();
            return ShowAlternativePicker(prescription!);
        }

        private Task ShowAlternativePicker(PlanPrescriptionDraft draft)
        {
            if (!draft.CanAdd) return Task.CompletedTask;
            return OpenDetail(app.LayoutPage("AddAlternative", async ct =>
            {
                var source = draft.Main.Option;
                var options = await app.ExerciseCatalogService.GetAlternativesAsync(app.Gym.Id, source.ExerciseId, source.OptionId, ct);
                var choices = new VerticalStackLayout { Spacing = 10 };
                foreach (var option in options.Where(option => draft.Accepts(option.Id) && option.Availability == Availability.Available))
                {
                    var snapshot = Rules.Snapshot(option);
                    var row = new Grid
                    {
                        ColumnDefinitions = [new(GridLength.Star), new(44)],
                        Padding = new Thickness(16, 13, 8, 13), MinimumHeightRequest = 80
                    };
                    var text = Ui.Stack(Ui.Label(snapshot.Name, 16, true), Ui.Label(OptionName(snapshot), 13, muted: true));
                    text.Spacing = 1;
                    text.VerticalOptions = LayoutOptions.Center;
                    row.Add(text);
                    row.Add(Ui.Icon("Add", 14, "PlanLink"), 1);
                    var tile = new Grid { Children = { Photo(snapshot, false), row } };
                    choices.Add(UI.Tap(Ui.Card(tile, 0, outlined: false), snapshot.Name + ", " + OptionName(snapshot),
                        () => Select(snapshot, search: false)));
                }
                var search = UI.Button("SearchExercise", () => app.PushAsync(app.ExercisePicker("AddAlternative",
                    option => Select(option, search: true))), true);
                search.Margin = new Thickness(20, 4, 20, 14);
                if (choices.Count == 0) choices.Add(Ui.Label("Ďalší cvik môžeš vybrať z knižnice.", 15, muted: true));
                return new FeatureContent(FeaturePage.Scroll(choices), Footer: search, ScrollBehindHeader: true, ScrollBehindFooter: true);
            }));

            async Task Select(OptionSnapshot option, bool search)
            {
                var added = draft.Add(option);
                if (prescription is null)
                {
                    // The menu adds directly to the open exercise in the unsaved plan.
                    Update(draft.Build());
                    expanded = draft.Main.Id;
                }
                else
                {
                    expanded = added;
                    dirty = true;
                }
                if (search)
                {
                    await app.BackAsync();
                    await app.BackAsync();
                }
                await app.BackAsync();
            }
        }
    }
}
