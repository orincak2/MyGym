using MyGym.Core;

namespace MyGym.Application;

public static class ThemeRules
{
    private const int DefaultLegacyRadius = 20;
    public const int DefaultCardRadius = 18;
    public const int DefaultButtonRadius = 14;
    public const int MaximumCornerRadius = 32;

    public static GymTheme Default(Guid gymId) => new(gymId, 1,
        new("#F1EFEE", "#FFFFFF", "#171717", "#5C5C5C", "#CA171E", "#FFFFFF", "#AC1F26", "#D9D6D5"),
        new("#101011", "#1C1C1E", "#FCFCFC", "#BCBCBF", "#E2212A", "#FFFFFF", "#FF7780", "#39393C"),
        "OpenSans", DefaultLegacyRadius, "MyGym");

    public static double CardCornerRadius(GymTheme theme) =>
        theme.CardRadius ?? (theme.Radius == DefaultLegacyRadius ? DefaultCardRadius : theme.Radius);

    public static int ButtonCornerRadius(GymTheme theme) =>
        theme.ButtonRadius ?? (theme.Radius == DefaultLegacyRadius ? DefaultButtonRadius :
            (int)Math.Round(theme.Radius, MidpointRounding.AwayFromZero));

    public static bool IsValid(GymTheme theme) =>
        theme.Version > 0 && theme.Radius is >= 8 and <= MaximumCornerRadius &&
        theme.CardRadius is null or >= 0 and <= MaximumCornerRadius &&
        theme.ButtonRadius is null or >= 0 and <= MaximumCornerRadius &&
        theme.FontKey is "OpenSans" or "System" &&
        !string.IsNullOrWhiteSpace(theme.Logo) && theme.Logo.Length <= 28 &&
        IsOptionalHexColor(theme.CardOutline?.LightColor) && IsOptionalHexColor(theme.CardOutline?.DarkColor) &&
        IsValidPalette(theme.Light) && IsValidPalette(theme.Dark) &&
        IsValidButtonColors(theme.Buttons?.Light, theme.Light) && IsValidButtonColors(theme.Buttons?.Dark, theme.Dark);

    private static bool IsValidButtonColors(ButtonColors? colors, Palette palette)
    {
        var fill = colors?.Background ?? palette.Accent;
        var text = colors?.Text ?? palette.OnAccent;
        return IsHexColor(fill) && IsHexColor(text) && Contrast(text, fill) >= 4.5;
    }

    private static bool IsOptionalHexColor(string? color) => color is null || IsHexColor(color);

    private static bool IsHexColor(string? color) => color is { Length: 7 } &&
        color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);

    public static bool IsValidPalette(Palette? palette)
    {
        if (palette is null)
            return false;
        var colors = new[] { palette.Background, palette.Surface, palette.Text, palette.Muted,
            palette.Accent, palette.OnAccent, palette.Error, palette.Border };
        return colors.All(IsHexColor) &&
            Contrast(palette.Text, palette.Surface) >= 4.5 &&
            Contrast(palette.Text, palette.Background) >= 4.5 &&
            Contrast(palette.Muted, palette.Surface) >= 4.5 &&
            Contrast(palette.OnAccent, palette.Accent) >= 4.5;
    }

    private static double Contrast(string first, string second)
    {
        static double Linear(int channel)
        {
            var x = channel / 255d;
            return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        static double Luminance(string hex)
        {
            var rgb = Convert.ToInt32(hex[1..], 16);
            return 0.2126 * Linear((rgb >> 16) & 255) + 0.7152 * Linear((rgb >> 8) & 255) + 0.0722 * Linear(rgb & 255);
        }
        var a = Luminance(first);
        var b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }
}
