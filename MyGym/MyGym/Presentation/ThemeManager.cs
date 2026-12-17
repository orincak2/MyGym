using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed class ThemeManager(IGymContextService gyms)
{
    private readonly Dictionary<Guid, GymTheme> _last = [];
    private GymTheme _active = ThemeRules.Default(Guid.Empty);
    private int _generation;

    public GymTheme Active => _active;

    public async Task ApplyAsync(Guid? gym, CancellationToken ct = default)
    {
        var generation = ++_generation;
        var fallback = ThemeRules.Default(gym ?? Guid.Empty);
        var next = fallback;
        if (gym is { } id)
        {
            next = _last.GetValueOrDefault(id, fallback);
            try
            {
                var candidate = await gyms.GetThemeAsync(id, ct);
                if (generation != _generation)
                    return;
                if (candidate.GymId == id && candidate.Version >= next.Version && ThemeRules.IsValid(candidate))
                    _last[id] = next = candidate;
            }
            catch (GymException) { }
        }
        if (generation != _generation)
            return;
        _active = next;
        Refresh();
    }

    internal void ApplySavedTheme(GymTheme saved)
    {
        if (saved.GymId != _active.GymId || saved.Version < _active.Version || !ThemeRules.IsValid(saved))
            return;
        ++_generation;
        _last[saved.GymId] = _active = saved;
        Refresh();
    }

    internal static void ApplyPreviewTheme(VisualElement scope, GymTheme candidate) =>
        PopulateTheme(scope.Resources, candidate, Microsoft.Maui.Controls.Application.Current?.RequestedTheme == AppTheme.Dark);

    public void Refresh()
    {
        if (Microsoft.Maui.Controls.Application.Current is not { } app)
            return;
        var dark = app.RequestedTheme == AppTheme.Dark;
        var previous = app.Resources.MergedDictionaries.OfType<SemanticDictionary>().SingleOrDefault();
        var semantic = new SemanticDictionary();
        var active = PopulateTheme(semantic, _active, dark);
        app.Resources.MergedDictionaries.Add(semantic);
        if (previous is not null)
            app.Resources.MergedDictionaries.Remove(previous);
#if ANDROID
        if (Platform.CurrentActivity?.Window is { } window)
        {
#pragma warning disable CA1422
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            {
                window.SetStatusBarColor(Android.Graphics.Color.ParseColor(active.Background));
                window.SetNavigationBarColor(Android.Graphics.Color.ParseColor(active.Background));
            }
#pragma warning restore CA1422
            var controller = AndroidX.Core.View.WindowCompat.GetInsetsController(window, window.DecorView);
            if (controller is not null)
            {
                controller.AppearanceLightStatusBars = app.RequestedTheme != AppTheme.Dark;
                controller.AppearanceLightNavigationBars = app.RequestedTheme != AppTheme.Dark;
            }
        }
#endif
    }

    private static readonly Palette DefaultDark = new("#000000", "#1C1C1E", "#FFFFFF", "#98989F",
        "#DB2639", "#FFFFFF", "#FF7780", "#48484A");
    private static readonly Palette PickerLight = new("#F8F8F8", "#FFFFFF", "#151515", "#666666",
        "#FF001B", "#FFFFFF", "#AC1F26", "#DDDDDD");

    private static Palette PopulateTheme(ResourceDictionary resources, GymTheme theme, bool dark)
    {
        var (palette, defaultGymDark) = ResolvePalette(dark ? theme.Dark : theme.Light, theme.GymId, dark);
        var nativeFont = theme.FontKey == "System";
        var body = nativeFont ? OperatingSystem.IsAndroid() ? "sans-serif" : "HelveticaNeue" : "Body";
        var strong = nativeFont ? OperatingSystem.IsAndroid() ? "sans-serif-medium" : "HelveticaNeue-Medium" : "Strong";
        Populate(resources, palette, body, strong, dark, defaultGymDark,
            ThemeRules.CardCornerRadius(theme), ThemeRules.ButtonCornerRadius(theme), theme.CardOutline,
            dark ? theme.Buttons?.Dark : theme.Buttons?.Light);
        return palette;
    }

    private static (Palette Palette, bool DefaultGymDark) ResolvePalette(Palette palette, Guid gymId, bool dark)
    {
        var defaults = ThemeRules.Default(gymId);
        var defaultPalette = palette == (dark ? defaults.Dark : defaults.Light);
        var defaultGymDark = dark && gymId != Guid.Empty &&
            (palette with { Accent = defaults.Dark.Accent, OnAccent = defaults.Dark.OnAccent }) == defaults.Dark;
        if (defaultGymDark)
            palette = DefaultDark with
            {
                Accent = palette.Accent == defaults.Dark.Accent ? DefaultDark.Accent : palette.Accent,
                OnAccent = palette.OnAccent
            };
        else if (defaultPalette)
            palette = dark
                ? palette with { Background = "#000000", Surface = "#191919", Accent = "#FF001B", Border = "#555555" }
                : palette with { Background = "#F8F8F8", Surface = "#FFFFFF", Accent = "#E60019", Border = "#DADADA" };
        else if (dark && palette.Background == defaults.Dark.Background)
            palette = palette with { Background = DefaultDark.Background };
        return (palette, defaultGymDark);
    }

    internal static void ApplyGymPickerPalette(VisualElement page)
    {
        var dark = Microsoft.Maui.Controls.Application.Current!.RequestedTheme == AppTheme.Dark;
        var palette = dark ? DefaultDark : PickerLight;
        Populate(page.Resources, palette, "Body", "Strong", dark, dark);
        page.Resources["CardBackground"] = new SolidColorBrush(Color.FromArgb(palette.Surface));
        if (!dark)
            page.Resources["Raised"] = Color.FromArgb("#EEEEEE");
    }

    internal static void ApplyGymPickerCardPalette(Border card, Gym gym)
    {
        var dark = Microsoft.Maui.Controls.Application.Current!.RequestedTheme == AppTheme.Dark;
        var configured = dark ? gym.PickerColors?.Dark : gym.PickerColors?.Light;
        var palette = configured is not null && ThemeRules.IsValidPalette(configured)
            ? ResolvePalette(configured, gym.Id, dark).Palette
            : dark ? DefaultDark : PickerLight;
        card.Resources["CardBackground"] = new SolidColorBrush(Color.FromArgb(palette.Surface));
        card.Resources["Text"] = Color.FromArgb(palette.Text);
        card.Resources["Muted"] = Color.FromArgb(palette.Muted);
        card.Resources["Accent"] = Color.FromArgb(palette.Accent);
        card.Resources["OnAccent"] = Color.FromArgb(palette.OnAccent);
    }

    private static void Populate(ResourceDictionary resources, Palette palette, string body, string strong, bool dark, bool defaultDark,
        double cardRadius = ThemeRules.DefaultCardRadius, int buttonRadius = ThemeRules.DefaultButtonRadius,
        CardOutlineSettings? cardOutline = null, ButtonColors? buttonColors = null)
    {
        var background = Color.FromArgb(palette.Background);
        var surface = Color.FromArgb(palette.Surface);
        var accent = Color.FromArgb(palette.Accent);
        var outline = Color.FromArgb(palette.Border);
        resources["Background"] = background;
        resources["Surface"] = surface;
        resources["Text"] = Color.FromArgb(palette.Text);
        resources["Muted"] = Color.FromArgb(palette.Muted);
        resources["Accent"] = accent;
        resources["CatalogHeartEmpty"] = Colors.Transparent;
        resources["CatalogRecentFade"] = new LinearGradientBrush(
            [new(background.WithAlpha(0), 0), new(background.WithAlpha(.13f), .23f),
             new(background.WithAlpha(.55f), .54f), new(background.WithAlpha(.93f), .84f), new(background, 1)],
            new Point(0, 0), new Point(1, 0));
        // Small plan actions sit on a card, so give the gym colour a little more contrast.
        resources["PlanLink"] = dark ? new Color(.83f * accent.Red + .17f,
            .83f * accent.Green + .17f, .83f * accent.Blue + .17f) : accent;
        resources["ExerciseTint"] = accent.WithAlpha(dark ? .22f : .12f);
        resources["PlanField"] = defaultDark ? Color.FromArgb("#303032") : background;
        resources["FilterTrack"] = defaultDark ? Color.FromArgb("#151517") : background;
        resources["EquipmentFadeLeft"] = new LinearGradientBrush(
            [new(surface.WithAlpha(.94f), 0), new(surface.WithAlpha(0), 1)], new Point(0, 0), new Point(1, 0));
        resources["EquipmentFadeRight"] = new LinearGradientBrush(
            [new(surface.WithAlpha(0), 0), new(surface.WithAlpha(.94f), 1)], new Point(0, 0), new Point(1, 0));
        resources["EquipmentSelected"] = new LinearGradientBrush(
            [new(accent.WithAlpha(.84f), 0), new(accent.WithAlpha(.29f), 1)], new Point(0, .8), new Point(1, 0));
        resources["PlanAlternative"] = defaultDark ? Color.FromArgb("#2C2C2E") : background;
        resources["PlanEquipment"] = defaultDark ? Color.FromArgb("#C3C3CA") : resources["Muted"];
        resources["PlanUnit"] = defaultDark ? Color.FromArgb("#B7B7BF") : resources["Muted"];
        resources["ScrollTopAccent"] = dark
            ? new LinearGradientBrush(new GradientStopCollection
            {
                new(accent.WithAlpha(.34f), 0), new(accent.WithAlpha(.14f), .48f), new(accent.WithAlpha(0), 1)
            }, new Point(0, 0), new Point(0, 1))
            : new SolidColorBrush(Colors.Transparent);
        resources["ScrollBottomFade"] = new LinearGradientBrush(
            [new(background.WithAlpha(0), 0), new(background.WithAlpha(.17f), .28f),
             new(background.WithAlpha(.64f), .50f), new(background.WithAlpha(.90f), .75f), new(background, 1)],
            new Point(0, 0), new Point(0, 1));
        resources["OnAccent"] = Color.FromArgb(palette.OnAccent);
        resources["PrimaryButtonBackground"] = Color.FromArgb(buttonColors?.Background ?? palette.Accent);
        resources["PrimaryButtonText"] = Color.FromArgb(buttonColors?.Text ?? palette.OnAccent);
        resources["Error"] = Color.FromArgb(palette.Error);
        resources["Raised"] = defaultDark ? Color.FromArgb("#272729") : surface;
        resources["MenuTint"] = (defaultDark ? Color.FromArgb("#202022") : surface)
            .WithAlpha(OperatingSystem.IsAndroid() && !OperatingSystem.IsAndroidVersionAtLeast(31) ? .96f : .85f);
        resources["SheetBackground"] = new SolidColorBrush(defaultDark ? Color.FromArgb("#38383A") : surface);
        resources["Outline"] = outline;
        resources["BorderBrush"] = new SolidColorBrush(outline);
        var cardColor = dark ? cardOutline?.DarkColor : cardOutline?.LightColor;
        resources["CardOutlineBrush"] = new SolidColorBrush(cardColor is null ? outline : Color.FromArgb(cardColor));
        resources["CardOutlineThickness"] = cardOutline?.Enabled == false ? 0d : 0.7d;
        resources["FlatCardOutlineThickness"] = cardOutline?.Enabled == true ? 0.7d : 0d;
        resources["CardBackground"] = defaultDark ? new SolidColorBrush(surface) :
            new LinearGradientBrush(new GradientStopCollection
            {
                new(surface, 0), new(Color.FromArgb(palette.Background).WithLuminosity(dark ? .065f : .98f), .65f), new(surface, 1)
            }, new Point(0, 0), new Point(1, 1));
        resources["Selection"] = accent.WithAlpha(.18f);
        resources["FontBody"] = body;
        resources["FontStrong"] = strong;
        resources["CardCornerRadius"] = new CornerRadius(cardRadius);
        resources["PlanCardShape"] = new PlanCardShape((float)cardRadius);
        resources["ButtonCornerRadius"] = buttonRadius;
    }

    private sealed class SemanticDictionary : ResourceDictionary;
}
