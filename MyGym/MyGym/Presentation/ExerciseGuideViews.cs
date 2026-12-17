using Microsoft.Maui.Layouts;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    // One guide for the catalogue, plan, equipment picker and active workout.
    private async Task<View> ExerciseInstructionsAsync(Exercise exercise, CancellationToken ct)
    {
        var steps = new VerticalStackLayout { Spacing = 0 };
        if (exercise.MediaKey is { } key && await media.ResolveAsync(key, ct) is { } resolved)
            steps.Add(new ExerciseMediaView(resolved));
        else if (exercise.SourceId == "0739")
            steps.Add(Ui.Row(PhasePhoto(false, "Spustenie"), PhasePhoto(true, "Vytlačenie")));
        else if (PlanEditor.PhotoSource(exercise.Id) is { } photo)
        {
            var image = new Image { Source = photo, HeightRequest = 162, Aspect = Aspect.AspectFit };
            SemanticProperties.SetDescription(image, exercise.Name);
            steps.Add(FilterTile(image, "FilterTrack", 13));
        }

        for (var index = 0; index < exercise.Steps.Length; index++)
        {
            if (index != 0)
            {
                var rule = Ui.Divider();
                rule.Margin = 0;
                rule.Opacity = .24;
                steps.Add(rule);
            }
            var number = Ui.Label((index + 1).ToString(), 13, true);
            number.HorizontalTextAlignment = TextAlignment.Center;
            number.VerticalTextAlignment = TextAlignment.Center;
            number.SetDynamicResource(Label.TextColorProperty, "PlanLink");
            var badge = FilterTile(number, "ExerciseTint", 13);
            badge.MinimumHeightRequest = 26;
            badge.VerticalOptions = LayoutOptions.Start;
            var text = Ui.Label(exercise.Steps[index], 15);
            text.SetDynamicResource(Label.TextColorProperty, "PlanEquipment");
            text.VerticalOptions = LayoutOptions.Center;
            text.LineHeight = 1.15;
            var row = new Grid { ColumnDefinitions = [new(26), new(GridLength.Star)], ColumnSpacing = 10,
                Padding = new Thickness(0, index == 0 ? 16 : 12, 0, index + 1 == exercise.Steps.Length ? 4 : 12) };
            row.Add(badge);
            row.Add(text, 1);
            steps.Add(row);
        }

        var host = new ContentView { Content = steps };
        View? muscles = null;
        var toggle = UI.PillSegments("Postup", "Svaly", false, showMuscles =>
        {
            host.Content = showMuscles ? muscles ??= MusclePanel(exercise) : steps;
            return Task.CompletedTask;
        }, compact: true, accentSelection: true, insetTrack: true);
        toggle.HorizontalOptions = LayoutOptions.Start;
        toggle.WidthRequest = 172;
        var guide = Ui.Stack(toggle, host);
        guide.Spacing = 12;
        return Ui.Card(guide, 14, outlined: false);
    }

    private static View PhasePhoto(bool second, string label)
    {
        // Each half of the source is a complete 4:3 view, clipped by its own rounded tile.
        var photo = new Image { Aspect = Aspect.AspectFill,
            Source = ImageSource.FromStream(_ => FileSystem.OpenAppPackageFileAsync("guide_0739.jpg")) };
        var picture = new AbsoluteLayout { IsClippedToBounds = true };
        AbsoluteLayout.SetLayoutFlags(photo, AbsoluteLayoutFlags.All);
        AbsoluteLayout.SetLayoutBounds(photo, new Rect(second ? 1 : 0, 0, 2, 1));
        picture.Add(photo);
        var title = Ui.Label(label, 13, true);
        title.TextColor = Colors.White;
        title.Margin = new Thickness(9, 0, 4, 8);
        title.VerticalOptions = LayoutOptions.End;
        var shade = new BoxView { Background = new LinearGradientBrush(
            [new(Colors.Transparent, .5f), new(Colors.Black.WithAlpha(.78f), 1)], new Point(0, 0), new Point(0, 1)) };
        var frame = new Grid { HeightRequest = 114, IsClippedToBounds = true, Children = { picture, shade, title } };
        frame.SizeChanged += (_, _) =>
        {
            if (frame.Width > 0) frame.HeightRequest = Math.Round(frame.Width * .75);
        };
        return FilterTile(frame, "Raised", 13);
    }

    private View MusclePanel(Exercise exercise)
    {
        var targets = ExerciseGuide.Muscles(exercise);
        if (targets.Length == 0)
            return Ui.Stack(Ui.Label("Zapojené svaly", 16, true), Ui.Label(exercise.Muscle));
        var body = new MuscleMap { HeightRequest = 226, WidthRequest = 115, VerticalOptions = LayoutOptions.Center };
        body.SetDynamicResource(MuscleMap.HighlightColor, "PlanLink");
        var choices = new VerticalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
        var dots = new List<Border>();
        var selected = 0;
        for (var i = 0; i < targets.Length; i++)
        {
            var index = i;
            var target = targets[i];
            var dot = FilterTile(new BoxView { Color = Colors.Transparent }, null, 5);
            dot.WidthRequest = dot.HeightRequest = 9;
            dot.VerticalOptions = LayoutOptions.Center;
            dots.Add(dot);
            var text = Ui.Stack(Ui.Label(target.Name, 15, true), Ui.Label(i == 0 ? "Hlavná partia" : "Ďalšia partia", 13, muted: true));
            text.Spacing = 0;
            var row = new Grid { ColumnDefinitions = [new(10), new(GridLength.Star)], ColumnSpacing = 7 };
            row.Add(dot);
            row.Add(text, 1);
            choices.Add(UI.Tap(row, target.Name, () => Select(index)));
        }
        if (targets.Length > 1)
        {
            var cycle = UI.GlassIconButton("SwapExercise", "Zvýrazniť ďalšiu partiu",
                () => Select((selected + 1) % targets.Length), 17);
            cycle.HorizontalOptions = LayoutOptions.Start;
            choices.Add(cycle);
        }
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 4 };
        grid.Add(choices);
        grid.Add(body, 1);
        _ = Select(0);
        return grid;

        Task Select(int index)
        {
            selected = index;
            for (var i = 0; i < dots.Count; i++)
            {
                dots[i].SetDynamicResource(VisualElement.BackgroundColorProperty, i == index ? "PlanLink" : "Muted");
                SemanticProperties.SetHint((View)choices.Children[i], i == index ? Texts.Get("SelectedSegment") : "");
            }
            var target = targets[index];
            body.Highlight(target.Group, target.Focus, target.Back);
            return Task.CompletedTask;
        }
    }
}
