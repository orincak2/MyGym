using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private const int WorkoutPreviewLimit = 2;

    private sealed record WorkoutPreviewExercise(string Name, int Sets);

    private async Task<View> HomeWorkoutCardAsync(Guid gymId, Func<CancellationToken, Task<PlanOverview>> readPlans,
        CancellationToken ct)
    {
        var owner = Session.Person.Id;
        if (await runtime.ResumeAsync(owner, ct) is { } draft)
        {
            var completed = draft.Sets.ToLookup(set => set.ItemId);
            var exercises = draft.Items.Select(item => new WorkoutPreviewExercise(
                item.Option.Name, item.Targets.Length > 0 ? item.Targets.Length : completed[item.Id].Count())).ToArray();
            return WorkoutPhotoCard("WorkoutInProgress", draft.Name, exercises,
                draft.Finish?.Submitted == true ? "CheckSave" : "ContinueWorkout", () => OpenWorkoutAsync(draft));
        }

        var overview = await readPlans(ct);
        var suggested = overview.Plans.Assigned.FirstOrDefault(item => item.Id == overview.RecommendedAssignmentId)?.Plan
            ?? overview.Plans.Own.FirstOrDefault(plan => plan.Id == overview.RecommendedOwnPlanId);
        if (suggested is null || PlanRotation.DayForGym(suggested, gymId) is not { } day)
        {
            if (overview.Plans.Own.Length > 0 || overview.Plans.Assigned.Length > 0)
                return WorkoutPhotoCard("TodayWorkout", "NoWorkoutToday", null, "ChooseWorkoutPlan",
                    () => SelectTabAsync(MainTab.Training));
            return WorkoutPhotoCard("TodayWorkout", "NoWorkoutToday", null, "CreateWorkout",
                () => StartWorkoutAsync(owner, Texts.Get("Training")));
        }

        var name = suggested.Document.Days.Length == 1 ? suggested.Document.Name : $"{suggested.Document.Name} · {day.Name}";
        return WorkoutPhotoCard("TodayWorkout", name, PreviewExercises(day), "StartWorkout",
            () => StartWorkoutAsync(owner, name, suggested, day.Id));
    }

    private static WorkoutPreviewExercise[] PreviewExercises(PlanDay day) =>
        day.Items.Select(item => new WorkoutPreviewExercise(item.Option.Name, item.Targets.Length)).ToArray();

    private View WorkoutPhotoCard(string heading, string name, WorkoutPreviewExercise[]? preview,
        string action, Func<Task> onAction, string? lastWorkout = null)
    {
        var headline = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 8 };
        headline.Add(Ui.Icon("Training", 18));
        var label = Ui.Label(heading, 16, true);
        label.VerticalOptions = LayoutOptions.Center;
        SemanticProperties.SetHeadingLevel(label, SemanticHeadingLevel.Level2);
        headline.Add(label, 1);
        View top = headline;
        if (lastWorkout is not null)
        {
            var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
            row.Add(headline);
            var date = Ui.Label(lastWorkout, 12, muted: true);
            date.HorizontalTextAlignment = TextAlignment.End;
            date.VerticalOptions = LayoutOptions.Center;
            row.Add(date, 1);
            top = row;
        }
        var caption = new VerticalStackLayout { Spacing = -4, Children = { Ui.Label(name, 23, true) } };
        var exerciseCount = preview is null ? null : WorkoutCount(preview.Length, "ExerciseCountOne", "ExerciseCountFew", "ExercisesCount");
        if (exerciseCount is not null)
            caption.Add(Ui.Label(exerciseCount, 14, muted: true));
        var intro = Ui.Stack(top, caption);
        intro.Spacing = 4;

        var body = Ui.Stack(intro);
        body.Spacing = 11;
        body.Padding = 15;
        if (preview is { Length: > 0 })
        {
            var rows = new VerticalStackLayout();
            foreach (var exercise in preview.Take(WorkoutPreviewLimit))
            {
                if (rows.Children.Count > 0)
                {
                    var line = Ui.Divider();
                    line.Margin = 0;
                    line.SetDynamicResource(BoxView.ColorProperty, "Outline");
                    rows.Add(line);
                }
                var row = new Grid
                {
                    ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
                    ColumnSpacing = 9,
                    Padding = new Thickness(0, 6)
                };
                var exerciseName = Ui.Label(exercise.Name, 14);
                exerciseName.MaxLines = 1;
                exerciseName.LineBreakMode = LineBreakMode.TailTruncation;
                row.Add(exerciseName);
                if (exercise.Sets > 0)
                {
                    var series = Ui.Label(WorkoutCount(exercise.Sets, "Set", "SetsFew", "Sets"), 12, muted: true);
                    series.VerticalOptions = LayoutOptions.Center;
                    row.Add(series, 1);
                }
                rows.Add(row);
            }
            var remaining = preview.Length - WorkoutPreviewLimit;
            if (remaining > 0)
            {
                var additional = Ui.Label("+ " + WorkoutCount(remaining,
                    "AdditionalExerciseOne", "AdditionalExercisesFew", "AdditionalExercises"), 14, muted: true);
                additional.Margin = new Thickness(0, 0, 0, body.Spacing);
                rows.Add(additional);
            }
            body.Add(rows);
        }

        body.Add(UI.Button(action, onAction, true));

        var card = new Grid();
        card.Add(HomeWorkoutPhoto(preview is { Length: > 0 } ? 174 : 126));
        card.Add(body);
        var surface = Ui.Card(card, 0, outlined: false);
        var description = string.Join(", ", new[] { Texts.Get(heading), Texts.Get(name), exerciseCount, Texts.Get(action) }
            .Where(text => !string.IsNullOrEmpty(text)));
        return UI.Tap(surface, description, onAction);
    }

    private static Grid HomeWorkoutPhoto(double height)
    {
        var photo = new Grid { HeightRequest = height, VerticalOptions = LayoutOptions.Start };
        var sideShade = new BoxView();
        var bottomFade = new BoxView();
        photo.Add(new ReferenceArtView("home"));
        photo.Add(sideShade);
        photo.Add(bottomFade);
        Ui.Decoration(photo);
        photo.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(VisualElement.BackgroundColor))
                RefreshGradients();
        };
        photo.SetDynamicResource(VisualElement.BackgroundColorProperty, "Surface");
        RefreshGradients();
        return photo;

        void RefreshGradients()
        {
            var surface = photo.BackgroundColor ?? Color.FromArgb("#1E1E1E");
            sideShade.Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(surface, 0), new(surface.WithAlpha(.93f), .34f),
                new(surface.WithAlpha(.72f), .52f), new(surface.WithAlpha(.10f), .92f)
            }, new Point(0, 0), new Point(1, 0));
            bottomFade.Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(surface.WithAlpha(0), .28f), new(surface.WithAlpha(.83f), .73f), new(surface, 1)
            }, new Point(0, 0), new Point(0, 1));
        }
    }

    private static string WorkoutCount(int count, string one, string few, string many) =>
        $"{count} {Texts.Get(count switch { 1 => one, >= 2 and <= 4 => few, _ => many })}";
}
