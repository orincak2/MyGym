using MyGym.Core;

namespace MyGym.Presentation;

// The notch is part of the clipping path so the scrolling page gradient shows through it.
internal sealed class PlanCardShape(float cornerRadius) : IShape
{
    public PathF PathForBounds(Rect bounds)
    {
        var left = (float)bounds.Left;
        var right = (float)bounds.Right;
        var top = (float)bounds.Top;
        var bottom = (float)bounds.Bottom;
        var center = (left + right) / 2;
        var notch = Math.Min(15f, (right - left) / 4);
        var radius = Math.Min(cornerRadius, Math.Min((bottom - top) / 2, center - left - notch));
        const float k = .55228475f; // Quarter-circle Bezier control distance.
        var c = radius * k;
        var n = notch * k;
        var path = new PathF();
        path.MoveTo(left + radius, top);
        path.LineTo(center - notch, top);
        path.CurveTo(center - notch, top + n, center - n, top + notch, center, top + notch);
        path.CurveTo(center + n, top + notch, center + notch, top + n, center + notch, top);
        path.LineTo(right - radius, top);
        path.CurveTo(right - radius + c, top, right, top + radius - c, right, top + radius);
        path.LineTo(right, bottom - radius);
        path.CurveTo(right, bottom - radius + c, right - radius + c, bottom, right - radius, bottom);
        path.LineTo(left + radius, bottom);
        path.CurveTo(left + radius - c, bottom, left, bottom - radius + c, left, bottom - radius);
        path.LineTo(left, top + radius);
        path.CurveTo(left, top + radius - c, left + radius - c, top, left + radius, top);
        path.Close();
        return path;
    }
}

public sealed partial class AppFlow
{
    private View PlanExerciseCard(PlanItem original, int position, Dictionary<Guid, Guid> choices)
    {
        var card = new Border { Padding = 0, Margin = new Thickness(0, 10, 0, 0) };
        card.SetDynamicResource(Border.StrokeShapeProperty, "PlanCardShape");
        card.SetDynamicResource(Border.StrokeProperty, "CardOutlineBrush");
        card.SetDynamicResource(Border.StrokeThicknessProperty, "FlatCardOutlineThickness");
        card.SetDynamicResource(VisualElement.BackgroundProperty, "CardBackground");

        var number = Ui.Label(position.ToString(Texts.Slovak), 14, true);
        number.Opacity = .34;
        number.FontAutoScalingEnabled = false;
        number.HorizontalTextAlignment = TextAlignment.Center;
        number.VerticalTextAlignment = TextAlignment.Center;
        number.VerticalOptions = LayoutOptions.Start;
        number.HeightRequest = 20;
        Ui.Decoration(number);

        Render();
        // The extra half-line overlaps the existing gutter without changing card spacing.
        return new Grid { Margin = new Thickness(0, -10, 0, 0), Children = { card, number } };

        void Render()
        {
            var item = original;
            if (choices.TryGetValue(original.Id, out var selected))
            {
                var index = Array.FindIndex(original.Alternatives, alt => alt.Option.OptionId == selected);
                if (index >= 0)
                {
                    var options = original.Alternatives.ToArray();
                    var active = options[index];
                    options[index] = new(original.Option, original.Targets);
                    item = original with { Option = active.Option, Targets = active.Targets, Alternatives = options, Note = null };
                }
                else choices.Remove(original.Id); // The plan was edited while this page was open.
            }

            var title = new Grid { ColumnDefinitions = [new(new GridLength(4, GridUnitType.Star)), new(GridLength.Star)] };
            title.Add(Ui.Label(item.Option.Name, 19.5, true));
            var equipment = Ui.Label(OptionName(item.Option), 13.5);
            equipment.SetDynamicResource(Label.TextColorProperty, "PlanEquipment");
            equipment.Margin = new Thickness(0, 0, 0, 14);
            var content = Ui.Stack(title, equipment);
            content.Spacing = 0;
            content.Padding = new Thickness(18, 13, 18, 10);
            foreach (var (index, target) in item.Targets.Index())
            {
                var line = Ui.Divider();
                line.Margin = 0;
                line.Opacity = .22;
                line.HeightRequest = .4;
                content.Add(line);
                content.Add(PlanSetRow(item.Option, index + 1, target));
            }
            if (item.Targets.Length == 0) content.Add(Ui.Label("Bez sérií", 13, muted: true));

            var main = new Grid { Children = { PlanEditor.Photo(item.Option, PlanEditor.PhotoStyle.Detail), content } };
            var description = $"{position}. {item.Option.Name}, {equipment.Text}\n{PlanEditor.SetLines(item)}";
            var rows = Ui.Stack(UI.Tap(main, description, () => PushAsync(PlanItemPage(item)), card));
            rows.Spacing = 0;
            foreach (var alternative in item.Alternatives)
            {
                var swap = new Grid
                {
                    Padding = new Thickness(18, 6), ColumnSpacing = 10,
                    ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)]
                };
                swap.SetDynamicResource(VisualElement.BackgroundColorProperty, "Raised");
                var name = Ui.Label(alternative.Option.Name, 14, true);
                name.VerticalTextAlignment = TextAlignment.Center;
                name.SetDynamicResource(Label.TextColorProperty, "PlanLink");
                swap.Add(name);
                swap.Add(Ui.Icon("SwapExercise", 17, "PlanLink"), 1);
                rows.Add(UI.Tap(swap, $"Vymeniť cvik za {alternative.Option.Name}", () =>
                {
                    if (alternative.Option.OptionId == original.Option.OptionId) choices.Remove(original.Id);
                    else choices[original.Id] = alternative.Option.OptionId;
                    Render();
                    return Task.CompletedTask;
                }));
            }
            card.Content = rows;
        }
    }

    private static Grid PlanSetRow(OptionSnapshot option, int index, SetTarget set)
    {
        var row = new Grid
        {
            MinimumHeightRequest = 36, ColumnSpacing = 4,
            ColumnDefinitions = [new(GridLength.Star), new(new GridLength(1.4, GridUnitType.Star)),
                new(new GridLength(1.3, GridUnitType.Star))]
        };
        var caption = $"{index}. séria";
        if (set.Kind != SetKind.Work) caption += $" · {PlanEditor.KindInfo(set.Kind).Code}";
        if (set.Side is Side.Left or Side.Right) caption += $" · {Texts.Get(set.Side.ToString())}";
        var label = Ui.Label(caption, 13);
        label.SetDynamicResource(Label.TextColorProperty, "PlanUnit");
        label.VerticalTextAlignment = TextAlignment.Center;
        row.Add(label);
        if (set.Assistance is not null) Metric(1, "−" + PlanEditor.Range(set.Assistance), "kg");
        else if (set.Load is not null) Metric(1, PlanEditor.Range(set.Load), option.Unit == LoadUnit.Level ? "stupeň" : "kg");
        else if (set.Kilometers is not null) Metric(set.Seconds is null ? 2 : 1, PlanEditor.Range(set.Kilometers), "km");
        if (set.Reps is not null) Metric(2, PlanEditor.Range(set.Reps), "opak.");
        else if (set.Seconds is not null) Metric(2, PlanEditor.Range(set.Seconds, 60), "min");
        return row;

        void Metric(int column, string value, string unit)
        {
            var amount = new Span { Text = value, FontSize = 16 };
            amount.SetDynamicResource(Span.FontFamilyProperty, "FontStrong");
            amount.SetDynamicResource(Span.TextColorProperty, "Text");
            var suffix = new Span { Text = " " + unit, FontSize = 13 };
            suffix.SetDynamicResource(Span.FontFamilyProperty, "FontBody");
            suffix.SetDynamicResource(Span.TextColorProperty, "PlanUnit");
            row.Add(new Label
            {
                FormattedText = new FormattedString { Spans = { amount, suffix } },
                HorizontalTextAlignment = TextAlignment.End, VerticalTextAlignment = TextAlignment.Center
            }, column);
        }
    }
}
