namespace MyGym.Presentation;

internal enum SheetStyle { Standard, Detail, Compact, Menu, PlanActions, Filters }

public partial class FeaturePage
{
    internal const double FilterInset = 20;
    private Grid? _sheet;
    private Grid? _filterSheet;
    private View? _sheetOpener;
    private bool? _screenExclusion;
    private bool? _footerExclusion;
    private bool _restoreNativeTabs;

    internal bool HasPanel => _sheet is not null;

    internal void ShowSheet(View title, View content, View? footer = null, View? opener = null,
        SheetStyle style = SheetStyle.Standard, View? leading = null)
    {
        if (!_appeared || HasPanel)
            return;
        BuildSheet(title, content, footer, opener, style, leading)();
    }

    internal Action PrepareFilterSheet(View title, View content, View footer, View opener, View leading) =>
        BuildSheet(title, content, footer, opener, SheetStyle.Filters, leading);

    private Action BuildSheet(View title, View content, View? footer, View? opener, SheetStyle style, View? leading)
    {
        Func<Task> closeAction = () =>
        {
            DismissSheet();
            return Task.CompletedTask;
        };
        var compact = style != SheetStyle.Standard;
        var menu = style == SheetStyle.Menu;
        var filters = style == SheetStyle.Filters;
        var plan = menu || style == SheetStyle.PlanActions;
        var close = _ui.GlassIconButton("Close", "Close", closeAction,
            size: menu ? 12 : plan || filters ? 14 : 19, compact: menu);
        if (filters) close.MinimumHeightRequest = 46;
        var header = new Grid { ColumnSpacing = menu ? 4 : 10 };
        if (filters)
        {
            header.ColumnDefinitions.Add(new(44));
            header.Add(close);
        }
        else if (menu)
        {
            // Equal side slots keep the title on the centre line of the dialog.
            header.ColumnDefinitions.Add(new(44));
            if (leading is not null) header.Add(leading);
        }
        header.ColumnDefinitions.Add(new(GridLength.Star));
        header.ColumnDefinitions.Add(new(filters ? GridLength.Auto : new GridLength(44)));
        header.Add(title, menu || filters ? 1 : 0);
        if (filters)
        {
            if (leading is not null) header.Add(leading, 2);
        }
        else header.Add(close, menu ? 2 : 1);
        var grip = new BoxView
        {
            WidthRequest = 40, HeightRequest = 4, CornerRadius = 2,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
        };
        grip.SetDynamicResource(BoxView.ColorProperty, "Muted");
        Ui.Decoration(grip);
        var handle = compact ? new Grid { HeightRequest = 12, Children = { grip } } : (View)grip;
        var heading = menu ? Ui.Stack(header) : Ui.Stack(handle, header);
        heading.Spacing = compact ? 0 : 8;
        var panelLayout = new Grid
        {
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)],
            RowSpacing = menu ? 0 : filters ? 7 : style is SheetStyle.Compact or SheetStyle.PlanActions ? 5 : 12,
            SafeAreaEdges = SafeAreaEdges.None
        };
        panelLayout.Add(heading);
        var viewport = new ScrollView
        {
            Content = content, SafeAreaEdges = SafeAreaEdges.None,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        };
        panelLayout.Add(viewport, 0, 1);
        if (footer is not null)
        {
            panelLayout.RowDefinitions.Add(new(GridLength.Auto));
            panelLayout.Add(footer, 0, 2);
        }

        double padding = menu ? 14 : 20;
        const float topRadius = 30;
        var panel = Ui.Panel(panelLayout, padding, new CornerRadius(topRadius, topRadius, 0, 0));
        if (compact)
            panel.Padding = new Thickness(padding, 2, padding, padding);
        if (filters)
        {
            // The equipment viewport reaches both edges. Other rows keep the sheet inset.
            panel.Padding = new Thickness(0, 2, 0, padding);
            heading.Margin = new Thickness(FilterInset, 0);
            if (footer is not null) footer.Margin = new Thickness(FilterInset, 0);
        }
        if (style == SheetStyle.Detail)
            panel.StrokeShape = new SheetOutline(topRadius);
        else if (plan || filters || style == SheetStyle.Compact)
            panel.StrokeThickness = 0;
        else
            panel.SetDynamicResource(VisualElement.BackgroundProperty, "SheetBackground");
        panel.VerticalOptions = menu ? LayoutOptions.Center : LayoutOptions.End;
        if (menu)
        {
            panel.HorizontalOptions = LayoutOptions.Center;
            panel.Padding = new Thickness(padding, 10, padding, 14);
            panel.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 };
        }
        var surface = new Grid { SafeAreaEdges = SafeAreaEdges.All, InputTransparent = true, CascadeInputTransparent = false };
#if ANDROID
        surface.SafeAreaEdges = SystemArea;
#endif
        surface.Add(panel);
        var shade = new BoxView { Color = Colors.Black.WithAlpha(.65f) };
        shade.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => DismissSheet()) });
        AutomationProperties.SetExcludedWithChildren(shade, true);

        var overlay = new Grid { ZIndex = 100, SafeAreaEdges = SafeAreaEdges.None, Children = { shade, surface } };
        if (compact && !menu)
            AddSheetDrag(heading, panel, shade, overlay);
        surface.SizeChanged += (_, _) => ConstrainPanel();
        if (!filters) content.MeasureInvalidated += (_, _) => Dispatcher.Dispatch(ConstrainPanel);
        if (filters)
        {
            // Build native controls once per catalog snapshot. Hidden filters never own input or focus.
            _filterSheet = overlay;
            overlay.IsVisible = false;
            Root.Add(overlay);
        }
        else close.Loaded += (_, _) => FocusCloseButton();
        return PresentSheet;

        void FocusCloseButton() => Dispatcher.Dispatch(() =>
        {
            if (_sheet == overlay && close.IsLoaded) close.SetSemanticFocus();
        });

        void PresentSheet()
        {
            if (!_appeared || HasPanel || filters && _filterSheet != overlay) return;
            _sheetOpener = opener;
            _screenExclusion = AutomationProperties.GetExcludedWithChildren(Screen);
            _footerExclusion = AutomationProperties.GetExcludedWithChildren(BottomLayer);
            AutomationProperties.SetExcludedWithChildren(Screen, true);
            AutomationProperties.SetExcludedWithChildren(BottomLayer, true);
            // The filter backdrop already intercepts taps. Its catalog has no playing media.
            if (!filters)
            {
                Screen.InputTransparent = true;
                ToggleMedia(false);
            }
            BottomLayer.IsVisible = false;
            _restoreNativeTabs = _usesNativeTabs && Shell.GetTabBarIsVisible(this);
            if (_restoreNativeTabs)
            {
                Shell.SetTabBarIsVisible(this, false);
                UpdateSafeArea();
            }
            _sheet = overlay;
            if (filters)
            {
                panel.CancelAnimations();
                shade.CancelAnimations();
                panel.TranslationY = 0;
                shade.Opacity = 1;
                overlay.IsVisible = true;
                if (viewport.ScrollY > 0) _ = viewport.ScrollToAsync(0, 0, false);
                FocusCloseButton();
            }
            else Root.Add(overlay);
            ConstrainPanel();
        }

        void ConstrainPanel()
        {
            if (_sheet != overlay || surface.Height <= 0 || surface.Width <= 2 * padding)
                return;
            if (filters)
            {
                // Reserve the largest filter configuration. Only the centre scrolls on short screens.
                panel.HeightRequest = Math.Min(770, surface.Height * .95);
                return;
            }
            if (menu) panel.WidthRequest = Math.Min(354, surface.Width - 40);
            var width = (menu ? panel.WidthRequest : surface.Width) - panel.Padding.HorizontalThickness;
            var desired = ((IView)heading).Measure(width, double.PositiveInfinity).Height +
                ((IView)content).Measure(width, double.PositiveInfinity).Height + panel.Padding.VerticalThickness + panelLayout.RowSpacing;
            if (footer is not null)
                desired += ((IView)footer).Measure(width, double.PositiveInfinity).Height + panelLayout.RowSpacing;
            var height = Math.Min(surface.Height * .86, Math.Ceiling(desired));
            if (Math.Abs(panel.HeightRequest - height) > .5)
                panel.HeightRequest = height;
        }
    }

    private void AddSheetDrag(View heading, Border panel, View shade, Grid overlay)
    {
        var pan = new PanGestureRecognizer();
        var initialOffset = 0d;
        var dismissing = false;
        pan.PanUpdated += async (_, drag) =>
        {
            if (_sheet != overlay || dismissing || panel.Height <= 0)
                return;

            switch (drag.StatusType)
            {
                case GestureStatus.Started:
                    panel.CancelAnimations();
                    shade.CancelAnimations();
                    initialOffset = panel.TranslationY;
                    break;
                case GestureStatus.Running:
                    panel.TranslationY = Math.Clamp(initialOffset + drag.TotalY, 0, panel.Height);
                    shade.Opacity = 1 - panel.TranslationY / panel.Height;
                    break;
                case GestureStatus.Completed:
                case GestureStatus.Canceled:
                    dismissing = drag.StatusType == GestureStatus.Completed &&
                        panel.TranslationY >= Math.Clamp(panel.Height * .18, 54, 96);
                    var easing = dismissing ? Easing.CubicIn : Easing.CubicOut;
                    await Task.WhenAll(panel.TranslateToAsync(0, dismissing ? panel.Height : 0, 175, easing),
                        shade.FadeToAsync(dismissing ? 0 : 1, 175, easing));
                    if (dismissing && _sheet == overlay)
                        DismissSheet();
                    break;
            }
        };
        heading.GestureRecognizers.Add(pan);
    }

    internal void DismissSheet(bool restoreFocus = true)
    {
        if (_sheet is not { } sheet)
            return;

        _sheet = null;
        if (sheet != _filterSheet &&
            Descendants(sheet).OfType<InputView>().FirstOrDefault(input => input.IsFocused) is { } focused)
        {
            _ = focused.HideSoftInputAsync(CancellationToken.None);
            focused.Unfocus();
        }
        if (sheet == _filterSheet) sheet.IsVisible = false;
        else Root.Remove(sheet);
        Screen.InputTransparent = false;
        AutomationProperties.SetExcludedWithChildren(Screen, _screenExclusion);
        AutomationProperties.SetExcludedWithChildren(BottomLayer, _footerExclusion);
        if (_restoreNativeTabs)
            Shell.SetTabBarIsVisible(this, true);
        _restoreNativeTabs = false;
        UpdateSafeArea();
        UpdateFloatingFooter();
        if (_appeared && sheet != _filterSheet) ToggleMedia(true);
        var opener = _sheetOpener;
        _sheetOpener = null;
        if (restoreFocus && opener is { IsLoaded: true }) opener.SetSemanticFocus();
    }

    private sealed class SheetOutline(float cornerRadius) : IShape
    {
        public PathF PathForBounds(Rect bounds)
        {
            var left = (float)bounds.Left;
            var top = (float)bounds.Top;
            var right = (float)bounds.Right;
            var bottom = (float)bounds.Bottom;
            var radius = Math.Min(cornerRadius, (float)Math.Min(bounds.Width / 2, bounds.Height));
            var control = radius * 0.55228475f;

            var path = new PathF();
            path.MoveTo(left, bottom);
            path.LineTo(left, top + radius);
            path.CurveTo(left, top + radius - control, left + radius - control, top, left + radius, top);
            path.LineTo(right - radius, top);
            path.CurveTo(right - radius + control, top, right, top + radius - control, right, top + radius);
            path.LineTo(right, bottom);
            // The fill closes the path. Keeping the outline open leaves the bottom edge unstroked.
            return path;
        }
    }
}
