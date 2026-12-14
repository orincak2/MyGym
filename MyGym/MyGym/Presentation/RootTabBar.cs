using Microsoft.Maui.Controls.Shapes;
using Sharpnado.MaterialFrame;

namespace MyGym.Presentation;

internal enum MainTab { Home, Training, Catalog, Calendar, Profile }

internal static class RootTabBar
{
    private const double BarHeight = 62;
    private const float Radius = 31;

    internal static string IconSource(MainTab tab, bool coaching) => tab switch
    {
        MainTab.Home when coaching => "tab_profile.png",
        MainTab.Home => "tab_home.png",
        MainTab.Training => "tab_training.png",
        MainTab.Catalog => "tab_catalog.png",
        MainTab.Calendar => "tab_calendar.png",
        _ => "tab_profile.png"
    };

    internal static View Create(Grid blurRoot, MainTab selected, bool coaching, Func<MainTab, string> title,
        Ui ui, Func<MainTab, Task> navigate)
    {
        var grid = new Grid { Padding = new Thickness(5), MinimumHeightRequest = BarHeight, SafeAreaEdges = SafeAreaEdges.None };
        foreach (var tab in Enum.GetValues<MainTab>())
        {
            var column = grid.ColumnDefinitions.Count;
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var active = tab == selected;
            var ink = active ? "Accent" : "Text";
            var icon = Ui.Icon(coaching && tab == MainTab.Home ? "Profile" : tab.ToString(), 22, ink);
            var caption = Ui.Label(title(tab), 10.5);
            caption.HorizontalTextAlignment = TextAlignment.Center;
            caption.MaxLines = 1;
            caption.LineBreakMode = LineBreakMode.TailTruncation;
            caption.SetDynamicResource(Label.TextColorProperty, ink);

            var content = new Grid
            {
                RowDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)],
                RowSpacing = 2,
                MinimumHeightRequest = 44,
                Padding = new Thickness(0, 3),
                SafeAreaEdges = SafeAreaEdges.None
            };
            content.Add(icon, 0, 1);
            content.Add(caption, 0, 2);
            var cell = new Border
            {
                Content = content,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 26 }
            };
            if (active)
                cell.SetDynamicResource(VisualElement.BackgroundColorProperty, "Selection");
            ui.Tap(content, active ? $"{title(tab)}, vybraná karta" : title(tab), () => navigate(tab), cell);
            grid.Add(cell, column);
        }

        var capsule = new Border
        {
            Content = grid,
            StrokeThickness = .8,
            StrokeShape = new RoundRectangle { CornerRadius = Radius }
        };
        capsule.SetDynamicResource(Border.StrokeProperty, "BorderBrush");
        capsule.SetDynamicResource(VisualElement.BackgroundColorProperty, "MenuTint");
        var shadow = new Shadow { Brush = Brush.Black, Opacity = .23f, Radius = 12, Offset = new Point(0, 3) };
        View surface;
        if (OperatingSystem.IsAndroid() && !OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            // Older Android devices avoid redrawing the moving page to produce a blur.
            capsule.Shadow = shadow;
            surface = capsule;
        }
        else
        {
            var glass = new MaterialFrame
            {
                Content = capsule,
                MaterialTheme = MaterialFrame.Theme.AcrylicBlur,
                AndroidBlurRadius = 17,
                AndroidBlurOverlayColor = Colors.Transparent,
                CornerRadius = Radius,
                BackgroundColor = Colors.Transparent,
                Padding = 0,
                Shadow = shadow
            };
            glass.SetAppTheme(MaterialFrame.MaterialBlurStyleProperty, MaterialFrame.BlurStyle.Light, MaterialFrame.BlurStyle.Dark);
#if ANDROID
            glass.AndroidBlurRootElement = blurRoot;
#endif
            surface = glass;
        }

        surface.Margin = new Thickness(12, 0, 12, OperatingSystem.IsAndroid() ? 14 : 8);
        surface.MaximumWidthRequest = 480;
        surface.VerticalOptions = LayoutOptions.End;
        return surface;
    }
}
