using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.Controls.Shapes;

namespace MyGym.Presentation;

internal sealed partial class Ui
{
    internal static View Icon(string key, double size = 24, string color = "Text")
    {
        var data = key switch
        {
            "Home" => "M3,10 L12,3 L21,10 L21,21 L15,21 L15,15 L9,15 L9,21 L3,21 Z",
            "Training" => "M2,9 L2,15 M5,6 L5,18 L8,18 L8,6 Z M8,12 L16,12 M16,6 L16,18 L19,18 L19,6 Z M22,9 L22,15",
            "Catalog" => "M3,18 L10,18 L14,12 L18,12 L18,5 L15,5 M14,12 L19,19 L22,19 M4,18 L2,21 L9,21 L10,18 M18,5 L20,3",
            "Calendar" => "M5,5 L19,5 Q21,5 21,7 L21,21 L3,21 L3,7 Q3,5 5,5 M7,2 L7,8 M17,2 L17,8 M3,10 L21,10 M7,14 L8,14 M12,14 L13,14 M17,14 L18,14 M7,18 L8,18 M12,18 L13,18",
            "Profile" => "M12,3 A4,4 0 1 1 11.99,3 M3,22 C3,11 21,11 21,22 Z",
            "Back" => "M15,3 L6,12 L15,21",
            "Next" => "M9,3 L18,12 L9,21",
            "Down" => "M5,8 L12,15 L19,8",
            "PlanChevron" => "M4,8 L12,15 L20,8",
            "Info" => "M10,10 L12,10 L12,19 M9,19 L15,19 M12,4 L12,4.7",
            "InfoCircle" => "M22,12 A10,10 0 1 1 2,12 A10,10 0 1 1 22,12 M11,11 L12,11 L12,17 M11,17 L13,17 M12,7 L12,7.5",
            "Unlink" => "M3,3 L21,21 M8,10 L4,14 A4.25,4.25 0 0 0 10,20 L14,16 M16,14 L20,10 A4.25,4.25 0 0 0 14,4 L10,8",
            "Repeat" => "M16,2 L20,6 L16,10 M20,6 L8,6 Q3,6 3,11 M8,14 L4,18 L8,22 M4,18 L16,18 Q21,18 21,13",
            "SwapExercise" => "M3,12 A9,9 0 0 1 19.5,7 L21,9 M21,3 L21,9 L15,9 M21,12 A9,9 0 0 1 4.5,17 L3,15 M3,21 L3,15 L9,15",
            "Swap" => "M3,7 L21,7 M17,3 L21,7 L17,11 M21,17 L3,17 M7,13 L3,17 L7,21",
            "Add" => "M5,12 L19,12 M12,5 L12,19",
            "MoveUp" => "M12,21 L12,3 M5,10 L12,3 L19,10",
            "MoveDown" => "M12,3 L12,21 M5,14 L12,21 L19,14",
            "Link" => "M10,14 L14,10 M8,10 L4,14 A4.25,4.25 0 0 0 10,20 L14,16 M16,14 L20,10 A4.25,4.25 0 0 0 14,4 L10,8",
            "Layers" => "M2,7 L12,2 L22,7 L12,12 Z M2,12 L12,17 L22,12 M2,17 L12,22 L22,17",
            "List" => "M3,5 L4,5 M8,5 L21,5 M3,12 L4,12 M8,12 L21,12 M3,19 L4,19 M8,19 L21,19",
            "Grip" => "M3,6 L21,6 M3,12 L21,12 M3,18 L21,18",
            "AddNote" => "M14,3 L5,3 Q3,3 3,5 L3,19 Q3,21 5,21 L19,21 Q21,21 21,19 L21,10 M7,10 L12,10 M7,15 L16,15 M19,1 L19,7 M16,4 L22,4",
            "Pencil" => "M3,17 L17,3 Q19,1 21,3 Q23,5 21,7 L7,21 L2,22 Z M15,5 L19,9",
            "Pin" => "M7,3 L17,3 L16,11 L20,15 L20,16 L4,16 L4,15 L8,11 Z M12,16 L12,22",
            "Reset" => "M3,4 L3,10 L9,10 M3,10 A9,9 0 1 1 5,18",
            "NoRest" => "M9,2 L15,2 M6,7 A9,9 0 0 0 18,20 M10,5 A9,9 0 0 1 21,16 M2,2 L22,22",
            "Search" => "M17,10 A7,7 0 1 1 3,10 A7,7 0 1 1 17,10 M15,15 L22,22",
            "Star" => "M12,2 L15,8 L22,9 L17,14 L18,22 L12,18 L6,22 L7,14 L2,9 L9,8 Z",
            "Heart" => "M12,21 C-5,10 3,-2 12,6 C21,-2 29,10 12,21 Z",
            "Bell" => "M4,18 L6,14 L6,9 C6,1 18,1 18,9 L18,14 L20,18 Z M9,21 Q12,24 15,21",
            "Location" => "M12,22 C9,18 5,13 5,9 A7,7 0 1 1 19,9 C19,13 15,18 12,22 Z M14.5,9 A2.5,2.5 0 1 1 9.5,9 A2.5,2.5 0 1 1 14.5,9",
            "Ticket" => "M0.61,11.43 L15.36,1.10 L17.65,4.38 Q15.28,9.71 21.09,9.30 L23.39,12.57 L8.64,22.90 L6.35,19.62 Q8.72,14.29 2.91,14.70 Z",
            "Qr" => "M2,2 L9,2 L9,9 L2,9 Z M15,2 L22,2 L22,9 L15,9 Z M2,15 L9,15 L9,22 L2,22 Z M15,15 L18,15 L18,18 L22,18 L22,22 L15,22 Z",
            "Trophy" => "M6,3 L18,3 L18,8 Q18,15 12,15 Q6,15 6,8 Z M6,5 L2,5 Q2,12 7,12 M18,5 L22,5 Q22,12 17,12 M12,15 L12,21 M8,21 L16,21",
            "Minus" => "M3,12 L21,12",
            "Clock" => "M22,12 A10,10 0 1 1 2,12 A10,10 0 1 1 22,12 M12,5 L12,12 L17,15",
            "Filter" => "M2,5 L8,5 M12,5 L22,5 M2,12 L14,12 M18,12 L22,12 M2,19 L5,19 M9,19 L22,19 M8,3 L12,3 L12,7 L8,7 Z M14,10 L18,10 L18,14 L14,14 Z M5,17 L9,17 L9,21 L5,21 Z",
            "Logout" => "M10,3 L3,3 L3,21 L10,21 M8,12 L22,12 M17,7 L22,12 L17,17",
            "Check" => "M3,12 L9,18 L21,5",
            "Circle" => "M22,12 A10,10 0 1 1 2,12 A10,10 0 1 1 22,12",
            "Close" => "M4,4 L20,20 M20,4 L4,20",
            "Trash" => "M3,6 L21,6 M8,6 L8,3 L16,3 L16,6 M5,6 L6,22 L18,22 L19,6 M10,10 L10,18 M14,10 L14,18",
            "Mail" => "M2,5 L22,5 L22,20 L2,20 Z M2,5 L12,13 L22,5",
            _ => "M5,12 L19,12 M12,5 L12,19"
        };
        var path = new Microsoft.Maui.Controls.Shapes.Path
        {
            Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(data)!,
            StrokeThickness = key switch { "Add" => 2.2, "Swap" => 2, "PlanChevron" => 2.8, "Info" => 2.3, _ => 1.7 },
            StrokeLineCap = key == "Add" ? PenLineCap.Flat : PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Aspect = Stretch.Uniform, WidthRequest = size, HeightRequest = size,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
        };
        path.SetDynamicResource(Shape.StrokeProperty, color);
        Decoration(path);
        return path;
    }

    internal View IconButton(string icon, string description, Func<Task> action, bool circle = false, string color = "Text")
    {
        var button = new Border
        {
            Content = Icon(icon, 23, color), WidthRequest = 44, HeightRequest = 44,
            StrokeThickness = circle ? 0.7 : 0, StrokeShape = new RoundRectangle { CornerRadius = 22 }
        };
        if (circle)
        {
            button.SetDynamicResource(VisualElement.BackgroundProperty, "CardBackground");
            button.SetDynamicResource(Border.StrokeProperty, "BorderBrush");
        }
        return Tap(button, description, action);
    }

    internal View BackButton(string description, Func<Task> action) =>
        GlassIconButton("Back", description, action, size: 15);

    internal View AddButton(string description, Func<Task> action) =>
        GlassIconButton("Add", description, action, size: 14);

    internal View GlassIconButton(string icon, string description, Func<Task> action, double size, bool compact = false)
    {
        var diameter = compact ? 32 : 42;
        var circle = new Border
        {
            Content = Icon(icon, size), WidthRequest = diameter, HeightRequest = diameter,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
            StrokeThickness = .8, StrokeShape = new RoundRectangle { CornerRadius = diameter / 2 }
        };
        var lightFill = new LinearGradientBrush(
            [new(Colors.Black.WithAlpha(.10f), 0), new(Colors.Black.WithAlpha(.035f), 1)], new Point(0, 0), new Point(0, 1));
        var darkFill = new LinearGradientBrush(
            [new(Colors.White.WithAlpha(.14f), 0), new(Colors.White.WithAlpha(.045f), 1)], new Point(0, 0), new Point(0, 1));
        circle.SetAppTheme(VisualElement.BackgroundProperty, lightFill, darkFill);
        circle.SetAppTheme(Border.StrokeProperty,
            new SolidColorBrush(Colors.Black.WithAlpha(.14f)), new SolidColorBrush(Colors.White.WithAlpha(.24f)));
        var target = new Grid { WidthRequest = 44, MinimumHeightRequest = compact ? 44 : 56, Children = { circle } };
        return Tap(target, description, action, circle);
    }

    internal T Tap<T>(T view, string description, Func<Task> action, View? feedbackSurface = null) where T : View
    {
        view.GestureRecognizers.Add(new TapGestureRecognizer { Command = new AsyncRelayCommand(() => GuardAsync(action)) });
        view.MinimumHeightRequest = Math.Max(44, view.MinimumHeightRequest);
        if (view is Layout layout)
        {
            foreach (var child in layout.Children.OfType<View>()) Decoration(child);
        }
        else if (view is Border { Content: View child })
            Decoration(child);
        SemanticProperties.SetDescription(view, Texts.Get(description));
        AutomationProperties.SetIsInAccessibleTree(view, true);
        TapFeedback.Attach(view, feedbackSurface);
        return view;
    }

    internal static void Decoration(View view)
    {
        view.InputTransparent = true;
        AutomationProperties.SetExcludedWithChildren(view, true);
    }

    internal static View Divider(bool vertical = false)
    {
        var view = new BoxView { Opacity = 0.65 };
        view.SetDynamicResource(BoxView.ColorProperty, "Muted");
        if (vertical) { view.WidthRequest = 0.7; view.Margin = new Thickness(0, 4); }
        else { view.HeightRequest = 0.7; view.Margin = new Thickness(0, 7); }
        return view;
    }

    internal View Segments(params Button[] buttons)
    {
        var grid = new Grid { ColumnSpacing = 0 };
        for (var i = 0; i < buttons.Length; i++)
        {
            var button = buttons[i];
            button.FontSize = 15;
            button.RemoveDynamicResource(Microsoft.Maui.Controls.Button.CornerRadiusProperty);
            button.CornerRadius = 14;
            button.MinimumHeightRequest = 44;
            if (button.BorderWidth > 0)
            {
                button.BorderWidth = 0;
                button.BackgroundColor = Colors.Transparent;
            }
            grid.ColumnDefinitions.Add(new(GridLength.Star)); grid.Add(button, i);
        }
        return Panel(grid, 1, new CornerRadius(18));
    }

    internal View PillSegments(string first, string second, bool secondSelected, Func<bool, Task> select,
        bool compact = false, bool accentSelection = false, bool insetTrack = false) =>
        PillSegments([first, second], secondSelected ? 1 : 0, index => select(index == 1),
            compact, accentSelection, insetTrack);

    internal View PillSegments(string[] titles, int selected, Func<int, Task> select,
        bool compact = false, bool accentSelection = true, bool insetTrack = false)
    {
        const int radius = 22;
        var verticalInset = accentSelection ? 2 : 0;
        var trackColor = insetTrack ? "FilterTrack" : compact ? "Background" : "Surface";
        var selectedFill = accentSelection ? "Accent" : "Raised";
        var selectedText = accentSelection ? "OnAccent" : "Text";
        var buttons = new Button[titles.Length];
        for (var i = 0; i < titles.Length; i++)
        {
            var index = i;
            buttons[i] = Button(titles[i], () => SelectAsync(index));
        }
        foreach (var button in buttons)
        {
            button.RemoveDynamicResource(Microsoft.Maui.Controls.Button.CornerRadiusProperty);
            button.CornerRadius = radius;
            button.MinimumHeightRequest = 2 * radius;
            button.FontSize = compact ? 12 : 15;
            button.Padding = compact ? new Thickness(8, 3) : titles.Length > 2 ? new Thickness(4, 6) : new Thickness(12, 6);
            button.BorderWidth = 0;
            button.ClearValue(VisualElement.BackgroundColorProperty);
            if (compact)
                button.MinimumWidthRequest = 68;
        }

        var row = Row(buttons);
        row.ColumnSpacing = 0;
        var track = new Border { Content = row, Padding = new Thickness(0, verticalInset), StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = radius + verticalInset } };
        track.SetDynamicResource(VisualElement.BackgroundColorProperty, trackColor);
        SetSelection(selected);
        return track;

        async Task SelectAsync(int index)
        {
            SetSelection(index);
            await select(index);
        }

        void SetSelection(int index)
        {
            for (var i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                button.SetDynamicResource(VisualElement.BackgroundColorProperty, i == index ? selectedFill : trackColor);
                button.SetDynamicResource(Microsoft.Maui.Controls.Button.TextColorProperty, i == index ? selectedText : "Muted");
                SemanticProperties.SetHint(button, i == index ? Texts.Get("SelectedSegment") : string.Empty);
            }
        }
    }

    internal Button TextButton(string text, Func<Task> action, string color = "Text")
    {
        var button = Button(text, action);
        button.BackgroundColor = Colors.Transparent;
        button.BorderWidth = 0;
        button.SetDynamicResource(Microsoft.Maui.Controls.Button.TextColorProperty, color);
        button.FontSize = 15;
        return button;
    }

    internal Button OutlineButton(string text, Func<Task> action) => Button(text, action);

    internal View MenuRow(string title, string icon, Func<Task> action, string? subtitle = null)
    {
        var text = Stack(Label(title, 18, true)); text.Spacing = 3;
        if (subtitle is not null) text.Add(Label(subtitle, 15, muted: true));
        var row = new Grid { ColumnDefinitions = [new(30), new(1), new(GridLength.Star), new(20)],
            ColumnSpacing = 14, MinimumHeightRequest = 48, Padding = new Thickness(2, 7) };
        row.Add(Icon(icon)); row.Add(Divider(true), 1); row.Add(text, 2); row.Add(Icon("Next", 17), 3);
        return Tap(row, title, action);
    }

    internal static View Brand(double size = 48)
    {
        var label = new Label { FontFamily = "Brand", FontSize = size, FontAttributes = FontAttributes.Italic,
            HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 12, 0, 22) };
        var my = new Span { Text = "My" }; my.SetDynamicResource(Span.TextColorProperty, "Text");
        var gym = new Span { Text = "Gym" }; gym.SetDynamicResource(Span.TextColorProperty, "Accent");
        label.FormattedText = new FormattedString { Spans = { my, gym } };
        return label;
    }

    internal static View GymLogo(string iconKey, double size = 65)
    {
        if (iconKey == "century")
            return new Image { Source = "century_gym_logo.png", HeightRequest = size, WidthRequest = size, Aspect = Aspect.AspectFit };
        var label = Label(iconKey == "mygym" ? "NG" : "MyGym", size * 0.6, true);
        label.HorizontalTextAlignment = TextAlignment.Center;
        label.VerticalTextAlignment = TextAlignment.Center;
        label.HeightRequest = size;
        return label;
    }
}
