namespace MyGym.Presentation;

internal sealed class ExerciseGraph : GraphicsView, IDrawable
{
    private static readonly BindableProperty Line = Colour("Line", Colors.Red);
    private static readonly BindableProperty Ink = Colour("Ink", Colors.White);
    private static readonly BindableProperty Muted = Colour("Muted", Colors.Gray);
    private static BindableProperty Colour(string name, Color initial) =>
        BindableProperty.Create(name, typeof(Color), typeof(ExerciseGraph), initial,
            propertyChanged: (sender, _, _) => ((ExerciseGraph)sender).Invalidate());

    private readonly decimal[] values;
    private readonly string[] dates;

    internal ExerciseGraph(decimal[] values, string[] dates)
    {
        this.values = values;
        this.dates = dates;
        SetDynamicResource(Line, "PlanLink");
        SetDynamicResource(Ink, "Text");
        SetDynamicResource(Muted, "PlanUnit");
        HeightRequest = 162;
        Drawable = this;
    }

    public void Draw(ICanvas canvas, RectF bounds)
    {
        if (bounds.Width < 30 || bounds.Height < 40 || values.Length == 0) return;
        var line = (Color)GetValue(Line);
        var ink = (Color)GetValue(Ink);
        var muted = (Color)GetValue(Muted);
        var n = Math.Min(values.Length, Math.Max(1, (int)(bounds.Width / 53)));
        var width = bounds.Width / n;
        var bottom = bounds.Height - 26;
        var maximum = Math.Max(.01m, values.TakeLast(n).Max());
        var points = values.TakeLast(n).Select((v, i) => new PointF((i + .5f) * width,
            bottom - (bottom - 26) * (float)(v / maximum))).ToArray();
        canvas.SaveState();
        canvas.Antialias = true;
        canvas.StrokeSize = 1;
        canvas.StrokeColor = muted.WithAlpha(.22f);
        canvas.StrokeDashPattern = [3, 4];
        for (int i = 0; i <= 3; i++)
        {
            var y = 16 + (bottom - 16) * i / 3;
            canvas.DrawLine(2, y, bounds.Width - 2, y);
        }
        canvas.RestoreState();
        if (n > 1)
        {
            var fill = new PathF();
            fill.MoveTo(points[0].X, bottom);
            foreach (var p in points) fill.LineTo(p.X, p.Y);
            fill.LineTo(points[^1].X, bottom);
            fill.Close();
            canvas.SaveState();
            canvas.SetFillPaint(new LinearGradientPaint
            {
                StartColor = line.WithAlpha(.35f), EndColor = line.WithAlpha(0),
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1)
            }, bounds);
            canvas.FillPath(fill);
            canvas.RestoreState();
        }
        canvas.StrokeSize = 2.6f;
        canvas.StrokeColor = line;
        for (int i = 1; i < n; i++) canvas.DrawLine(points[i - 1], points[i]);
        for (int i = 0; i < n; i++)
        {
            var p = points[i];
            var index = values.Length - n + i;
            canvas.FillColor = i == n - 1 ? ink : line;
            canvas.FillCircle(p.X, p.Y, i == n - 1 ? 4.5f : 3.2f);
            var text = values[index].ToString("0.##", Texts.Slovak);
            canvas.FontColor = ink;
            canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
            canvas.FontSize = Math.Min(13, width / Math.Max(1, text.Length * .64f));
            canvas.DrawString(text, i * width, p.Y - 24, width, 18, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.Font = Microsoft.Maui.Graphics.Font.Default;
            canvas.FontColor = muted;
            canvas.FontSize = 12;
            canvas.DrawString(dates[index], i * width, bottom + 4, width, 20, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}
