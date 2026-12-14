namespace MyGym.Presentation;

internal sealed class HeaderScrollEdge : GraphicsView, IDrawable
{
    internal const float FadeHeight = 24;
    private const float OverlapFadeHeight = 52;
    private readonly Page _page;
    private readonly BoxView _topAccent;
    private Color? _color;
    private LinearGradientPaint? _paint;
    private float _overlappedHeaderHeight;

    internal HeaderScrollEdge(Page page, BoxView topAccent)
    {
        _page = page;
        _topAccent = topAccent;
        HeightRequest = FadeHeight;
        VerticalOptions = LayoutOptions.Start;
        ZIndex = 1;
        Opacity = 0;
        IsVisible = false;
        Drawable = this;
        Ui.Decoration(this);
        topAccent.PropertyChanged += (_, args) =>
        {
            if (_overlappedHeaderHeight > 0 && args.PropertyName is nameof(Opacity) or nameof(Background) or nameof(IsVisible))
            {
                _paint = null;
                Invalidate();
            }
        };
    }

    internal void SetOffset(double offset) => Opacity = Math.Clamp(offset / FadeHeight, 0, 1);

    internal void SetOverlappedHeaderHeight(double height)
    {
        if (_overlappedHeaderHeight == (float)height)
            return;
        _overlappedHeaderHeight = (float)height;
        HeightRequest = height > 0 ? height + OverlapFadeHeight : FadeHeight;
        _paint = null;
        Invalidate();
    }

    public void Draw(ICanvas canvas, RectF bounds)
    {
        var background = _page.BackgroundColor ?? Colors.Transparent;
        if (_paint is null || _color != background)
        {
            _color = background;
            PaintGradientStop[] stops;
            if (_overlappedHeaderHeight > 0)
            {
                var gradientHeight = _overlappedHeaderHeight + OverlapFadeHeight;
                var opaqueHeight = Math.Max(0, _overlappedHeaderHeight - 22);
                var lowerFadeHeight = _overlappedHeaderHeight + 22;
                stops =
                [
                    new(0, TintedBackground(background, 0)),
                    new(opaqueHeight / gradientHeight, TintedBackground(background, opaqueHeight)),
                    new(_overlappedHeaderHeight / gradientHeight, TintedBackground(background, _overlappedHeaderHeight).WithAlpha(.74f)),
                    new(lowerFadeHeight / gradientHeight, TintedBackground(background, lowerFadeHeight).WithAlpha(.34f)),
                    new(1, TintedBackground(background, gradientHeight).WithAlpha(0))
                ];
            }
            else
                stops = [new(0, background), new(.5f, background.WithAlpha(.45f)), new(1, background.WithAlpha(0))];
            _paint = new LinearGradientPaint(stops, new Point(0, 0), new Point(0, 1));
        }
        canvas.SetFillPaint(_paint, bounds);
        canvas.FillRectangle(bounds);
    }

    private Color TintedBackground(Color background, float y)
    {
        if (!_topAccent.IsVisible || _topAccent.Opacity <= 0 || _topAccent.HeightRequest <= 0 ||
            _topAccent.Background is not LinearGradientBrush { GradientStops.Count: > 0 } accent)
            return background;

        var origin = Math.Max(0, Y + ((Parent as VisualElement)?.Y ?? 0) - _topAccent.Y);
        var position = (float)Math.Clamp((origin + y) / _topAccent.HeightRequest, 0, 1);
        // The page gradient uses the same accent color at each stop and varies its opacity.
        var stops = accent.GradientStops;
        var color = stops[0].Color;
        var opacity = color.Alpha;
        for (var index = 1; index < stops.Count; index++)
        {
            var before = stops[index - 1];
            var after = stops[index];
            opacity = after.Color.Alpha;
            if (position <= after.Offset)
            {
                var fraction = Math.Clamp((position - before.Offset) / Math.Max(.001f, after.Offset - before.Offset), 0, 1);
                opacity = before.Color.Alpha + (after.Color.Alpha - before.Color.Alpha) * fraction;
                break;
            }
        }

        var strength = opacity * (float)_topAccent.Opacity;
        return new Color(
            background.Red + (color.Red - background.Red) * strength,
            background.Green + (color.Green - background.Green) * strength,
            background.Blue + (color.Blue - background.Blue) * strength,
            background.Alpha);
    }
}
