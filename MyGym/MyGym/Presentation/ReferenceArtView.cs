namespace MyGym.Presentation;

// The selected mockups are retained unmodified. Only text-free photographic
// regions are drawn; all labels, controls, borders and navigation remain native.
internal sealed class ReferenceArtView : GraphicsView
{
    private static readonly Dictionary<string, byte[]> Images = [];
    private static readonly SemaphoreSlim Loading = new(1);
    private string _key;
    private Microsoft.Maui.Graphics.IImage? _image;
    internal void SetArt(string key) { _key = key; if (IsLoaded) _ = LoadAsync(); }
    internal ReferenceArtView(string key)
    {
        _key = key;
        InputTransparent = true;
        Loaded += async (_, _) => await LoadAsync();
        SizeChanged += (_, _) => Invalidate();
        Unloaded += (_, _) => { Drawable = null; _image?.Dispose(); _image = null; };
    }

    private async Task LoadAsync()
    {
            var key = _key;
            var file = key == "home" ? "home.png" : key.StartsWith("exercise-") || key.StartsWith("equipment-") ? "catalog.png" : "training.png";
            await Loading.WaitAsync();
            try
            {
                if (!Images.TryGetValue(file, out var bytes))
                {
                    await using var stream = await FileSystem.OpenAppPackageFileAsync("reference-art/" + file);
                    using var buffer = new MemoryStream(); await stream.CopyToAsync(buffer);
                    bytes = buffer.ToArray(); Images[file] = bytes;
                }
                var crop = key switch
                {
                    "home" => new RectF(97, 640, 463, 189),
                    "plate" => new RectF(603, 583, 226, 211),
                    "dumbbell" => new RectF(198, 956, 300, 183),
                    "exercise-cardio" => new RectF(262, 395, 108, 84),
                    "exercise-legs" => new RectF(262, 505, 108, 83),
                    "exercise-back" => new RectF(262, 617, 108, 82),
                    "exercise-chest" => new RectF(262, 728, 108, 81),
                    "equipment-cardio" => new RectF(875, 395, 108, 84),
                    "equipment-legs" => new RectF(875, 505, 108, 83),
                    "equipment-back" => new RectF(875, 728, 108, 81),
                    "equipment-chest" => new RectF(875, 617, 108, 82),
                    _ => new RectF(546, 944, 281, 192)
                };
                if (_key == key && IsLoaded)
                {
                    using var data = new MemoryStream(bytes, false);
                    var image = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(data);
                    _image?.Dispose(); _image = image;
                    Drawable = new Art(image, crop); Dispatcher.Dispatch(Invalidate);
                }
            }
            catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
            finally { Loading.Release(); }
    }

    internal static string? ExerciseArt(string name)
    {
        if (name.Contains("páse", StringComparison.OrdinalIgnoreCase) || name.Contains("pás", StringComparison.OrdinalIgnoreCase)) return "exercise-cardio";
        if (name.Contains("leg press", StringComparison.OrdinalIgnoreCase)) return "exercise-legs";
        if (name.Contains("sťahovanie kladky", StringComparison.OrdinalIgnoreCase)) return "exercise-back";
        if (name.Contains("tlak", StringComparison.OrdinalIgnoreCase) && name.Contains("jednoru", StringComparison.OrdinalIgnoreCase)) return "exercise-chest";
        return null;
    }

    private sealed class Art(Microsoft.Maui.Graphics.IImage image, RectF crop) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF area)
        {
            var scale = MathF.Max(area.Width / crop.Width, area.Height / crop.Height);
            var x = (area.Width - crop.Width * scale) / 2 - crop.X * scale;
            var y = (area.Height - crop.Height * scale) / 2 - crop.Y * scale;
            canvas.SaveState(); canvas.ClipRectangle(area);
            canvas.DrawImage(image, x, y, image.Width * scale, image.Height * scale);
            canvas.RestoreState();
        }
    }
}
