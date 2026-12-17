namespace MyGym.Presentation;

// One touch surface keeps the finger captured as it crosses the individual letters.
internal sealed class CatalogAlphabet : Grid, IDrawable
{
    private static readonly BindableProperty InkProperty = BindableProperty.Create(nameof(Ink), typeof(Color),
        typeof(CatalogAlphabet), Colors.White, propertyChanged: Repaint);
    private static readonly BindableProperty AccentProperty = BindableProperty.Create(nameof(Accent), typeof(Color),
        typeof(CatalogAlphabet), Colors.Red, propertyChanged: Repaint);
    private static readonly BindableProperty SelectedProperty = BindableProperty.Create(nameof(Selected), typeof(Color),
        typeof(CatalogAlphabet), Colors.White, propertyChanged: Repaint);

    private Color Ink => (Color)GetValue(InkProperty);
    private Color Accent => (Color)GetValue(AccentProperty);
    private Color Selected => (Color)GetValue(SelectedProperty);
    private static void Repaint(BindableObject view, object oldValue, object newValue) =>
        ((CatalogAlphabet)view).drawing.Invalidate();

    private const float RailWidth = 34;
    private readonly GraphicsView drawing = new() { InputTransparent = true };
    internal GraphicsView TouchRail { get; } = new() { WidthRequest = RailWidth, HorizontalOptions = LayoutOptions.End };
    private List<(string Letter, int Position)> letters = [];
    private int active;
    private int? tracking;
    private float fingerY;
    private float pull;

    public CatalogAlphabet(Action<int> goTo)
    {
        Grid.SetRow(this, 2);
        // The magnifier can float above the cards. Only the narrow rail captures touches.
        WidthRequest = 98;
        HorizontalOptions = LayoutOptions.End;
        InputTransparent = true;
        CascadeInputTransparent = false;
        drawing.Drawable = this;
        Children.Add(drawing);
        Children.Add(TouchRail);
        SetDynamicResource(InkProperty, "PlanLink");
        SetDynamicResource(AccentProperty, "Accent");
        SetDynamicResource(SelectedProperty, "OnAccent");
        SemanticProperties.SetDescription(TouchRail, "Abecedný zoznam cvikov");
        TouchRail.StartInteraction += (sender, args) =>
        {
            Move(sender, args);
            if (tracking.HasValue) AnimatePull(1);
        };
        TouchRail.DragInteraction += Move;
        TouchRail.EndInteraction += (sender, args) =>
        {
            Move(sender, args);
            tracking = null;
            AnimatePull(0);
        };
        TouchRail.CancelInteraction += (_, _) =>
        {
            tracking = null;
            AnimatePull(0);
        };

        void Move(object? sender, TouchEventArgs args)
        {
            if (args.Touches.Length == 0 || Height <= 0 || letters.Count == 0) return;
            fingerY = Math.Clamp(args.Touches[0].Y, 0, (float)Height);
            var index = Math.Min((int)(fingerY * letters.Count / Height), letters.Count - 1);
            drawing.Invalidate();
            if (tracking == index) return;
            tracking = active = index;
            goTo(letters[index].Position);
        }
    }

    private void AnimatePull(float target)
    {
        this.AbortAnimation("IndexPull");
        new Animation(value =>
        {
            pull = (float)value;
            drawing.Invalidate();
        }, pull, target).Commit(this, "IndexPull", 16, target > 0 ? 90u : 150u, Easing.CubicOut);
    }

    public void Update(List<(string Letter, int Position)> entries)
    {
        this.AbortAnimation("IndexPull");
        pull = 0;
        letters = entries;
        tracking = null;
        active = 0;
        IsVisible = letters.Count > 1;
        drawing.Invalidate();
    }

    public void Highlight(int position)
    {
        if (tracking.HasValue || letters.Count == 0) return;
        var index = Math.Max(0, letters.FindLastIndex(item => item.Position <= position));
        if (active == index) return;
        active = index;
        drawing.Invalidate();
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (letters.Count == 0 || Height <= 0) return;
        float step = (float)Height / letters.Count;
        float axis = (float)Width - RailWidth / 2;
        canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
        canvas.FontSize = Math.Min(12, step * .8f);
        for (int i = 0; i < letters.Count; i++)
        {
            float y = (i + .5f) * step;
            float distance = (y - fingerY) / 42f;
            float x = axis - 11 * pull * MathF.Exp(-.5f * distance * distance);
            if (i == active)
            {
                canvas.FillColor = Accent;
                canvas.FillCircle(x, y, Math.Min(10.5f, step / 2));
            }
            canvas.FontColor = i == active ? Selected : Ink;
            canvas.DrawString(letters[i].Letter, x - RailWidth / 2, i * step, RailWidth, step,
                HorizontalAlignment.Center, VerticalAlignment.Center);
        }
        if (pull <= 0 || Height < 46) return;
        float cx = axis - 48, cy = Math.Clamp(fingerY, 23, (float)Height - 23);
        canvas.Alpha = pull;
        canvas.FillColor = Colors.Black.WithAlpha(.26f);
        canvas.FillCircle(cx, cy, 23);
        canvas.FillColor = Accent;
        canvas.FillCircle(cx, cy, 21);
        canvas.FontColor = Selected;
        canvas.FontSize = letters[active].Letter.Length > 1 ? 17 : 22;
        canvas.DrawString(letters[active].Letter, cx - 21, cy - 21, 42, 42,
            HorizontalAlignment.Center, VerticalAlignment.Center);
        canvas.Alpha = 1;
    }
}
