using Microsoft.Maui.Controls.Shapes;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private sealed record ExerciseLine(CatalogItem Item, string Subtitle, string? Letter = null, string? Count = null,
        bool Indexed = false);
    private sealed record EquipmentLine(CatalogFilterEquipment Equipment, int Count);
    private sealed record RecentLine(RecentExercise[] Entries, bool Indexed);
    private sealed record CatalogMessage(string? Text, bool OfferCustom, bool Indexed = false);

    private sealed class CatalogTemplates(DataTemplate exercise, DataTemplate recent, DataTemplate equipment,
        DataTemplate message) : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => item switch
        {
            ExerciseLine => exercise, RecentLine => recent, EquipmentLine => equipment, _ => message
        };
    }

    private static void SetCatalogIcon(View target, bool selected, bool fill)
    {
        if (target is not Grid grid || grid.Children.FirstOrDefault() is not Border { Content: Shape icon }) return;
        icon.SetDynamicResource(Shape.StrokeProperty, selected ? "PlanLink" : "Text");
        if (fill) icon.SetDynamicResource(Shape.FillProperty, selected ? "PlanLink" : "CatalogHeartEmpty");
    }

    private View CatalogExerciseCard(Func<Exercise, Task> select, Func<CatalogItem, Task> toggle, bool recent = false)
    {
        var title = Ui.Label("", recent ? 18 : 16, true);
        title.LineBreakMode = LineBreakMode.TailTruncation;
        title.MaxLines = 3;
        var subtitle = Ui.Label("", 13);
        subtitle.SetDynamicResource(Label.TextColorProperty, "PlanUnit");
        subtitle.MaxLines = 2;
        subtitle.LineBreakMode = LineBreakMode.TailTruncation;
        var text = Ui.Stack(title, subtitle);
        text.Spacing = 5;
        text.VerticalOptions = LayoutOptions.Center;
        text.Margin = new Thickness(15, 11, 0, 11);
        var photo = new ContentView { InputTransparent = true };
        var target = new Grid
        {
            ColumnDefinitions = [new(new GridLength(65, GridUnitType.Star)), new(new GridLength(35, GridUnitType.Star))],
            MinimumHeightRequest = recent ? 116 : 96
        };
        target.Add(photo);
        Grid.SetColumnSpan(photo, 2);
        target.Add(text);
        var heart = FilterTile(Ui.Icon("Heart", 15), null, 17);
        heart.HeightRequest = heart.WidthRequest = 33;
        heart.HorizontalOptions = heart.VerticalOptions = LayoutOptions.Center;
        heart.SetAppThemeColor(VisualElement.BackgroundColorProperty, Colors.White.WithAlpha(.88f),
            Color.FromArgb("#CA252528"));
        var favorite = new Grid { Children = { heart }, WidthRequest = 44, HeightRequest = 44,
            Margin = new Thickness(0, 2, 2, 0), HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start };
        var card = Ui.Card(new Grid { Children = { target, favorite } }, 0, outlined: false);
        UI.Tap(target, "ExerciseDetail", () => target.BindingContext is ExerciseLine line
            ? select(line.Item.Exercise) : Task.CompletedTask, card);
        UI.Tap(favorite, "AddFavorite", () => favorite.BindingContext is ExerciseLine line
            ? toggle(line.Item) : Task.CompletedTask, heart);
        var letter = Ui.Label("", 17, true);
        letter.SetDynamicResource(Label.TextColorProperty, "PlanLink");
        var count = Ui.Label("", 12, muted: true);
        count.VerticalOptions = LayoutOptions.Center;
        var section = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
            Margin = new Thickness(0, 5, 0, 7) };
        section.Add(letter);
        section.Add(count, 1);
        var row = Ui.Stack(section, card);
        row.Spacing = 0;
        Guid? previous = null;
        Image? reusable = null;
        row.BindingContextChanged += (_, _) =>
        {
            if (row.BindingContext is not ExerciseLine line) return;
            if (!recent) row.Padding = new Thickness(20, 0, line.Indexed ? 35 : 20, 10);
            var exercise = line.Item.Exercise;
            if (previous != exercise.Id)
            {
                if (reusable is not null && PlanEditor.PhotoSource(exercise.Id) is { } source)
                    reusable.Source = source;
                else
                    photo.Content = PlanEditor.Photo(exercise.Id, PlanEditor.PhotoStyle.Catalog, out reusable);
                previous = exercise.Id;
            }
            title.Text = exercise.Name;
            subtitle.Text = line.Subtitle;
            section.IsVisible = line.Letter is not null;
            letter.Text = line.Letter;
            count.Text = line.Count;
            SemanticProperties.SetDescription(target, $"{exercise.Name}, {line.Subtitle}");
            SemanticProperties.SetDescription(favorite,
                Texts.Get(line.Item.Favorite ? "RemoveFavorite" : "AddFavorite") + ", " + exercise.Name);
            SetCatalogIcon(favorite, line.Item.Favorite, true);
        };
        return row;
    }

    private View CatalogRecents(CatalogFilters filters, Func<Exercise, Task> select, Func<CatalogItem, Task> toggle)
    {
        const double spacing = 10;
        var arrow = Ui.Icon("Down", 11, "PlanUnit");
        var title = Ui.Label("Naposledy cvičené", 17, true);
        title.VerticalOptions = LayoutOptions.Center;
        var heading = new Grid { ColumnDefinitions = [new(GridLength.Star), new(20)] };
        heading.Add(title);
        heading.Add(arrow, 1);
        var carousel = new CollectionView
        {
            SelectionMode = SelectionMode.None, HeightRequest = 117,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { ItemSpacing = spacing },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        };
        carousel.ItemTemplate = new DataTemplate(() =>
        {
            var card = CatalogExerciseCard(select, toggle, recent: true);
            card.SetBinding(VisualElement.WidthRequestProperty, static (CollectionView view) => view.Width,
                source: carousel, converter: new RecentWidth());
            return card;
        });
        // Keep the fade inside the scrolling row, clear of the alphabet and its touch area.
        var fade = new BoxView { WidthRequest = 36, HorizontalOptions = LayoutOptions.End, AnchorX = 1 };
        fade.SetDynamicResource(VisualElement.BackgroundProperty, "CatalogRecentFade");
        Ui.Decoration(fade);
        var viewport = new Grid { Children = { carousel, fade } };
        var row = Ui.Stack(heading, viewport);
        double offset = 0;
        carousel.Scrolled += (_, args) =>
        {
            offset = args.HorizontalOffset;
            UpdateFade();
        };
        carousel.SizeChanged += (_, _) => UpdateFade();
        row.Spacing = 2;
        UI.Tap(heading, "Naposledy cvičené", () =>
        {
            filters.RecentExpanded = !filters.RecentExpanded;
            Show();
            return Task.CompletedTask;
        });
        row.BindingContextChanged += (_, _) =>
        {
            if (row.BindingContext is not RecentLine recent) return;
            row.Padding = new Thickness(20, 0, recent.Indexed ? 35 : 20, 12);
            offset = 0;
            carousel.ItemsSource = recent.Entries.Select(e => new ExerciseLine(e.Exercise.Item, LastSet(e))).ToArray();
            UpdateFade();
        };
        Show();
        return row;

        void UpdateFade()
        {
            if (row.BindingContext is not RecentLine recent) return;
            int count = recent.Entries.Length;
            var contentWidth = count * RecentWidth.For(carousel.Width) + (count - 1) * spacing;
            var remaining = contentWidth - carousel.Width - offset;
            fade.ScaleX = count > 1 ? Math.Clamp(remaining / fade.WidthRequest, 0, 1) : 0;
        }

        void Show()
        {
            viewport.IsVisible = filters.RecentExpanded;
            arrow.Rotation = filters.RecentExpanded ? 180 : 0;
            SemanticProperties.SetHint(heading, filters.RecentExpanded ? "Zbaliť" : "Rozbaliť");
        }
    }

    private sealed class RecentWidth : IValueConverter
    {
        public static double For(double width) => width > 0 ? Math.Max(180, width - 46) : 262d;

        public object Convert(object? value, Type type, object? parameter, System.Globalization.CultureInfo culture) =>
            For(value is double width ? width : 0);
        public object ConvertBack(object? value, Type type, object? parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private static string LastSet(RecentExercise recent)
    {
        var values = recent.Set.Input.Values;
        string? weight = values.AssistanceGrams is { } assistance ? $"−{Number(assistance / 1000m)} kg" :
            values.Load is not { } load ? null : recent.Set.Option.Unit == LoadUnit.Level
                ? $"{load} {Texts.Get("UnitLevel")}" : $"{Number(load / 1000m)} kg";
        var performance = values.Reps is { } reps
            ? weight is null ? $"{reps} opak." : $"{weight} × {reps}" : weight;
        return string.Join(" · ", new[] { $"{recent.Date:d. M.}", performance,
            values.DurationMs is { } duration ? Duration(duration) : null,
            values.DistanceMeters is { } distance ? $"{Number(distance / 1000m)} km" : null }.OfType<string>());
    }

    private View CatalogEquipmentRow(CatalogFilterData data)
    {
        var image = new Image { Aspect = Aspect.AspectFill };
        var tile = FilterTile(image, "Surface", 12);
        tile.WidthRequest = tile.HeightRequest = 52;
        tile.VerticalOptions = LayoutOptions.Center;
        var title = Ui.Label("", 16, true);
        var count = Ui.Label("", 13, muted: true);
        var group = Ui.Stack(title, count);
        group.Spacing = 3;
        group.VerticalOptions = LayoutOptions.Center;
        var row = new Grid
        {
            ColumnDefinitions = [new(52), new(GridLength.Star), new(16)], MinimumHeightRequest = 70,
            ColumnSpacing = 12, Padding = new Thickness(20, 0)
        };
        row.Add(tile);
        row.Add(group, 1);
        row.Add(Ui.Icon("Next", 11, "PlanUnit"), 2);
        var divider = Ui.Divider();
        divider.Margin = new Thickness(84, 0, 20, 0);
        divider.Opacity = .22;
        var cell = Ui.Stack(row, divider);
        cell.Spacing = 0;
        UI.Tap(row, "Equipment", () => row.BindingContext is EquipmentLine line
            ? PushAsync(EquipmentDetailPage(line.Equipment.Id)) : Task.CompletedTask);
        cell.BindingContextChanged += (_, _) =>
        {
            if (cell.BindingContext is not EquipmentLine line) return;
            title.Text = line.Equipment.Name;
            count.Text = FilterCount(line.Count);
            image.Source = FilterPhotoSource(EquipmentPhoto(line.Equipment, data));
            SemanticProperties.SetDescription(row, $"{title.Text}, {count.Text}");
        };
        return cell;
    }

    private View CatalogEnd(bool picker)
    {
        var message = Ui.Label("", 15, muted: true);
        message.HorizontalTextAlignment = TextAlignment.Center;
        var row = Ui.Stack(message);
        if (!picker)
        {
            var add = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.Center,
                Children = { Ui.Icon("Add", 15, "PlanLink"), FilterLabel("OwnExercise", 15, true, true) } };
            var button = Ui.Card(add, 14, outlined: false);
            row.Add(UI.Tap(button, "OwnExercise", () => PushAsync(PersonalExercisePage())));
        }
        row.BindingContextChanged += (_, _) =>
        {
            if (row.BindingContext is not CatalogMessage end) return;
            row.Padding = new Thickness(20, 10, end.Indexed ? 35 : 20, 12);
            message.IsVisible = end.Text is not null;
            message.Text = end.Text is null ? "" : Texts.Get(end.Text);
            if (!picker) ((View)row.Children[1]).IsVisible = end.OfferCustom;
        };
        return row;
    }
}
