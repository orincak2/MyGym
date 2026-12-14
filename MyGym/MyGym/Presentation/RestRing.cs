namespace MyGym.Presentation;

internal sealed class RestRing : GraphicsView, IDrawable
{
    internal double Progress { get; set; } = 1;
    internal RestRing() { Drawable = this; WidthRequest = 146; HeightRequest = 146; }
    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var diameter = MathF.Min(dirtyRect.Width, dirtyRect.Height) - 10;
        var x = (dirtyRect.Width - diameter) / 2;
        var y = (dirtyRect.Height - diameter) / 2;
        canvas.StrokeSize = 4; canvas.StrokeColor = Color.FromArgb("#656565");
        canvas.DrawEllipse(x, y, diameter, diameter);
        canvas.StrokeColor = Color.FromArgb("#FF001B"); canvas.StrokeLineCap = LineCap.Round;
        var sweep = (float)Math.Clamp(Progress, 0, 1) * 359.9f;
        canvas.DrawArc(x, y, diameter, diameter, 90, 90 - sweep, true, false);
    }
}
