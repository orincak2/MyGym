using MyGym.Core;

namespace MyGym.Presentation;

// Vlastná silueta pohára, so skleneným vrcholom pre platinu.
internal sealed class TrophyIcon : GraphicsView, IDrawable
{
    private readonly TrophyGrade _grade;
    private static PathF Shape(string data) => Microsoft.Maui.Graphics.PathBuilder.Build(data);
    private static readonly PathF Handles = Shape("M15 13L5 13Q5 32 22 33M49 13L59 13Q59 32 42 33");
    private static readonly PathF Cup = Shape("M13 9L51 9C50 26 47 36 36 40L35 48L44 51L44 55L20 55L20 51L29 48L28 40C17 36 14 26 13 9Z");
    private static readonly PathF Facet = Shape("M33 11L48 11Q46 33 33 38Z");
    private static readonly PathF Glint = Shape("M17 11L22 11Q22 28 27 35Q18 30 17 11Z");
    private static readonly PathF Star = Shape("M32 15L35 21L42 22L37 27L38 34L32 30L26 34L27 27L22 22L29 21Z");
    private static readonly PathF Crystal = Shape("M12 16L21 5L43 5L52 16L32 41Z");
    private static readonly PathF Cut = Shape("M12 16L52 16M21 5L25 16L32 41L39 16L43 5M25 16L32 5L39 16");
    internal TrophyIcon(TrophyGrade grade, double size)
    {
        _grade = grade;
        HeightRequest = WidthRequest = size;
        HorizontalOptions = LayoutOptions.Center;
        VerticalOptions = LayoutOptions.Center;
        Drawable = this;
        Ui.Decoration(this);
    }

    public void Draw(ICanvas c, RectF area)
    {
        var (light, mid, deep) = _grade switch
        {
            TrophyGrade.Platinum => ("#F2FEFF", "#61D8FE", "#4856BE"),
            TrophyGrade.Gold => ("#FFF0A3", "#FFBF20", "#A65B00"),
            TrophyGrade.Silver => ("#F9FCFF", "#C1CDDD", "#596780"),
            _ => ("#FFD1A3", "#DA8953", "#8F4324")
        };
        var edge = Color.FromArgb(deep);
        c.SaveState();
        c.Antialias = true;
        var scale = Math.Min(area.Width, area.Height) / 64;
        c.Scale(scale, scale);
        c.StrokeLineJoin = LineJoin.Round;
        c.StrokeColor = edge; c.StrokeSize = 5; c.DrawPath(Handles);
        c.StrokeColor = Color.FromArgb(mid); c.StrokeSize = 3; c.DrawPath(Handles);
        c.FillColor = edge; c.FillRoundedRectangle(16, 54, 32, 6, 2);
        c.FillColor = Color.FromArgb(mid); c.FillRoundedRectangle(19, 54, 26, 3, 1);
        Paint(Cup, light, mid);
        c.StrokeSize = 1.4f; c.StrokeColor = edge; c.DrawPath(Cup);
        Paint(Facet, mid, deep);
        Paint(Glint, "#FFFFFF", light);
        if (_grade == TrophyGrade.Platinum)
        {
            Paint(Crystal, light, mid);
            c.StrokeSize = 1.7f; c.DrawPath(Crystal); c.DrawPath(Cut);
        }
        else
        {
            Paint(Star, deep, deep);
            c.StrokeColor = edge; c.StrokeSize = 4; c.DrawLine(12, 9, 52, 9);
            c.StrokeColor = Color.FromArgb(light); c.StrokeSize = 2; c.DrawLine(12, 8, 52, 8);
        }
        c.RestoreState();
        void Paint(PathF path, string a, string b)
        {
            c.SetFillPaint(new LinearGradientPaint { StartColor = Color.FromArgb(a), EndColor = Color.FromArgb(b),
                StartPoint = new Point(0, 0), EndPoint = new Point(1, .6) }, path.Bounds);
            c.FillPath(path);
        }
    }
}
