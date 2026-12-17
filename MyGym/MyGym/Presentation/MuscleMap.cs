namespace MyGym.Presentation;

internal sealed partial class MuscleMap : GraphicsView, IDrawable
{
    private sealed record Region(string Group, int Index, string Data, bool Outline = false)
    {
        public PathF Path { get; } = Microsoft.Maui.Graphics.PathBuilder.Build(Data);
    }

    private string? _group;
    private string? _focus;
    private bool _back;
    private readonly IReadOnlyDictionary<string, Color>? _activity;
    private float _top;
    private float _span = 244;
    private float _inset;
    private float _opacity = 1;
    private readonly Dictionary<Color, LinearGradientPaint> _paints = [];
    private BitmapExportContext? _drawing;
    private Microsoft.Maui.Graphics.IImage? _image;
    private (string? Group, string? Focus, bool Back, Color Accent) _rendered;
    private static readonly Color Ink = Color.FromArgb("#272729");
    private static readonly Color BaseTone = Color.FromArgb("#95959C");
    // Draw the three bands with their own paint. On Android the preceding shader
    // otherwise remains active when changing only the fill colour of a clipped path.
    private static readonly Dictionary<string, PathF> ChestBands = new()
    {
        ["Horná časť"] = Microsoft.Maui.Graphics.PathBuilder.Build("M0.6 43C7.2 40.1 13.7 38 16.3 40.5L21 47Q11 45 0.6 48Z"),
        ["Stred"] = Microsoft.Maui.Graphics.PathBuilder.Build("M0.6 48Q11 45 21 47L25 52.6L23.6 54Q13 52 0.55 55Z"),
        ["Dolná časť"] = Microsoft.Maui.Graphics.PathBuilder.Build("M0.55 55Q13 52 23.6 54C18 59.4 12.5 62.9 3.8 60.7Q0.7 59.9 0.5 57.2Z")
    };

    internal MuscleMap(bool back, IReadOnlyDictionary<string, Color> activity, double height)
    {
        _back = back;
        _activity = activity;
        _span = 244;
        HeightRequest = height;
        WidthRequest = height * 103 / 244;
        HorizontalOptions = LayoutOptions.Center;
        VerticalOptions = LayoutOptions.Center;
        Drawable = this;
        Ui.Decoration(this);
    }

    // The exercise guide always shows the complete figure. The filter keeps its own zoom.
    internal void Highlight(string group, string? focus, bool back)
    {
        (_group, _focus, _back) = (group, focus, back);
        Invalidate();
    }

    internal event Action<string>? PartTapped;
    internal void StopZoom() => this.AbortAnimation("MuscleZoom");

    internal MuscleMap()
    {
        Drawable = this;
        Unloaded += (_, _) => ReleaseDrawing();
        SetDynamicResource(AccentProperty, "Accent");
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, args) =>
        {
            if (args.GetPosition(this) is not Point point || Height <= _inset || point.Y > Height - _inset) return;
            var scale = ScaleFor((float)Width, (float)Height - _inset);
            var x = (float)Math.Abs(point.X - Width / 2) / scale;
            var y = (float)point.Y / scale + _top;
            var hit = (_back ? Back : Front).Concat(Limbs)
                .Where(r => !r.Outline && r.Group.Length > 0 && r.Path.Bounds.Contains(x, y))
                .MinBy(r => r.Path.Bounds.Width * r.Path.Bounds.Height);
            if (hit is not null) PartTapped?.Invoke(Part(hit.Group));
        };
        GestureRecognizers.Add(tap);
        AutomationProperties.SetExcludedWithChildren(this, true); // Accessible choices flank the figure.
    }

    // Animate the drawing window, never the layout. A second tap starts from the current frame.
    internal void SelectPart(string? group, string? focus, float inset, Action<float> positionLabels)
    {
        StopZoom();
        var (top, span) = group switch
        {
            "Nohy" => (84f, 155f),
            "Brucho" => (37f, 111f),
            "Ruky" when focus == "Predlaktie" => (26f, 128f),
            "Krk" => (0f, 83f),
            null => (0f, 244f),
            _ => (3f, 121f)
        };
        bool back = group == "Chrbát" || focus is "Triceps" or "Zadné" or "Zadok" or "Zadné stehná" or "Lýtka";
        bool flip = back != _back;
        bool change = _group != group && _group != null && group != null;
        var (fromTop, fromSpan, fromInset, fromOpacity) = (_top, _span, _inset, _opacity);
        if (!IsLoaded || (!change && !flip && top == _top && span == _span && inset == _inset))
            Frame(1);
        else
            new Animation(Frame).Commit(this, "MuscleZoom", 16, 310, Easing.CubicInOut);

        void Frame(double value)
        {
            var t = (float)value;
            float arc = 4 * t * (1 - t);
            _top = fromTop + (top - fromTop) * t;
            _span = fromSpan + (span - fromSpan) * t + (change || flip ? 28 * arc : 0);
            _inset = fromInset + (inset - fromInset) * t;
            _opacity = (fromOpacity + (1 - fromOpacity) * t) * (flip ? 1 - .75f * arc : 1);
            if (!flip || t >= .5f)
                (_group, _focus, _back) = (group, focus, back);
            positionLabels(_inset);
            Invalidate();
        }
    }

    internal static BindableProperty HighlightColor => AccentProperty;
    private static readonly BindableProperty AccentProperty = BindableProperty.Create(
        "HighlightColor", typeof(Color), typeof(MuscleMap), Color.FromArgb("#DC2439"),
        propertyChanged: (target, _, _) => ((MuscleMap)target).Invalidate());
    // Include both hands (the widest paths reach +/-59.5) and the tip of each foot.
    private const int BodyWidth = 122;
    private const int BodyHeight = 246;
    private float ScaleFor(float width, float height) =>
        Math.Min(width / (_activity is null ? BodyWidth : 103f), height / _span);
    private static string Part(string raw) => raw switch { "Lýtka" => "Nohy", "Predlaktia" => "Ruky", _ => raw };

    public void Draw(ICanvas canvas, RectF area)
    {
        var height = area.Height - _inset;
        if (height <= 0) return;
        var scale = ScaleFor(area.Width, height);
        var accent = (Color)GetValue(AccentProperty);
        canvas.SaveState();
        canvas.Antialias = true;
        canvas.Alpha = _opacity;
        canvas.ClipRectangle(0, 0, area.Width, height);
        if (_activity is not null)
        {
            canvas.Translate(area.Width / 2, 0);
            canvas.Scale(scale, scale);
            DrawBody(canvas, accent);
        }
        else
        {
            // Panning and zooming change the viewport only. Rasterise the vector
            // paths just once per highlight, including a change of theme.
            var state = (_group, _focus, _back, accent);
            if (_image is null || state != _rendered)
            {
                ReleaseDrawing();
                const int resolution = 4;
                _drawing = new Microsoft.Maui.Graphics.Platform.PlatformBitmapExportService()
                    .CreateContext(BodyWidth * resolution, BodyHeight * resolution, 1);
                var layer = _drawing.Canvas;
                layer.Antialias = true;
                layer.Translate(BodyWidth * resolution / 2f, 0);
                layer.Scale(resolution, resolution);
                DrawBody(layer, accent);
                _image = _drawing.Image;
                _rendered = state;
            }
            canvas.DrawImage(_image, (area.Width - BodyWidth * scale) / 2, -_top * scale,
                BodyWidth * scale, BodyHeight * scale);
        }
        canvas.RestoreState();
    }

    private void ReleaseDrawing()
    {
        _image?.Dispose();
        _image = null;
        _drawing?.Dispose();
        _drawing = null;
    }

    private void DrawBody(ICanvas canvas, Color accent)
    {
        for (var side = 0; side < 2; side++)
        {
            foreach (var region in _back ? Back : Front) DrawRegion(region);
            foreach (var region in Limbs) DrawRegion(region);
            canvas.Scale(-1, 1);
        }
        void DrawRegion(Region region)
        {
            var path = region.Path;
            if (!region.Outline)
            {
                var lit = IsSelected(region);
                var tone = _activity?.GetValueOrDefault(Part(region.Group)) ?? (lit ? accent : BaseTone);
                if (!_paints.TryGetValue(tone, out var paint))
                {
                    _paints[tone] = paint = new LinearGradientPaint
                    {
                        StartColor = tone.WithLuminosity(Math.Min(.88f, tone.GetLuminosity() + .10f)),
                        EndColor = tone.WithLuminosity(Math.Max(.15f, tone.GetLuminosity() - .13f)),
                        StartPoint = new Point(0, 0), EndPoint = new Point(1, .6)
                    };
                }
                canvas.SetFillPaint(paint, path.Bounds);
                canvas.FillPath(path);
                if (region.Group == "Hrudník" && _group == "Hrudník" && _focus is not null &&
                    ChestBands.TryGetValue(_focus, out var band))
                {
                    canvas.SetFillPaint(new LinearGradientPaint
                    {
                        StartColor = accent.WithLuminosity(.63f), EndColor = accent,
                        StartPoint = new Point(0, 0), EndPoint = new Point(1, .6)
                    }, band.Bounds);
                    canvas.FillPath(band);
                }
            }
            canvas.StrokeSize = region.Outline ? .48f : .76f;
            canvas.StrokeColor = region.Outline ? Ink.WithAlpha(.52f) : Ink;
            canvas.DrawPath(path);
        }
    }

    private bool IsSelected(Region region)
    {
        if (_group == "Hrudník" && _focus == "Pílovitý sval") return region.Group == "Chrbát";
        if (Part(region.Group) != _group) return false;
        if (_focus is null) return true;
        var i = region.Index;
        return _group switch
        {
            "Hrudník" => false, // Clip the selected band within the pectoral outline.
            "Ruky" => (_focus == "Predlaktie") == (region.Group == "Predlaktia"),
            "Nohy" when region.Group == "Lýtka" => _focus == "Lýtka",
            "Nohy" => _focus switch
            {
                "Predné stehná" or "Zadné stehná" => i is 1 or 2 or 3,
                "Zadok" => i == 0, "Vnútorné stehná" => i is 0 or 4, "Vonkajšie stehná" => i == 2, _ => false
            },
            "Brucho" => _focus switch { "Horné" => i == 0, "Stred" => i is 1 or 2, "Dolné" => i == 3, _ => i == 4 },
            "Chrbát" => _focus switch { "Šírka" => i == 2, "Stred" => i is 1 or 2, "Kríže" => i == 3, _ => i == 0 },
            "Ramená" => _focus switch { "Predné" => i == 1, "Bočné" => i == 0, _ => true },
            _ => true
        };
    }
}
