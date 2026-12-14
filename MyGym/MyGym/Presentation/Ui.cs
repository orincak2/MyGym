using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.Controls.Shapes;
using MyGym.Application;

namespace MyGym.Presentation;

internal sealed partial class Ui(Func<Page?> foreground)
{
    private static readonly BindableProperty CardCornersProperty = BindableProperty.CreateAttached(
        "CardCorners", typeof(CornerRadius), typeof(Ui), new CornerRadius(ThemeRules.DefaultCardRadius),
        propertyChanged: (target, _, value) =>
            ((Border)target).StrokeShape = new RoundRectangle { CornerRadius = (CornerRadius)value });

    internal static Label Label(string text, double size = 15, bool bold = false, bool muted = false)
    {
        var label = new Label { Text = Texts.Get(text), FontSize = size, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(Microsoft.Maui.Controls.Label.TextColorProperty, muted ? "Muted" : "Text");
        label.SetDynamicResource(Microsoft.Maui.Controls.Label.FontFamilyProperty, bold ? "FontStrong" : "FontBody");
        return label;
    }

    internal static VerticalStackLayout Stack(params View[] children)
    {
        var stack = new VerticalStackLayout { Spacing = 16 };
        foreach (var child in children)
            stack.Add(child);
        return stack;
    }

    internal static Grid Row(params View[] children)
    {
        var row = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < children.Length; i++)
        {
            row.ColumnDefinitions.Add(new(GridLength.Star));
            row.Add(children[i], i, 0);
        }
        return row;
    }

    internal static Border Card(View content, double padding = 16, bool outlined = true)
    {
        var card = new Border { Padding = padding, Content = content,
            StrokeShape = new RoundRectangle { CornerRadius = ThemeRules.DefaultCardRadius } };
        card.SetDynamicResource(CardCornersProperty, "CardCornerRadius");
        card.SetDynamicResource(VisualElement.BackgroundProperty, "CardBackground");
        card.SetDynamicResource(Border.StrokeProperty, "CardOutlineBrush");
        card.SetDynamicResource(Border.StrokeThicknessProperty, outlined ? "CardOutlineThickness" : "FlatCardOutlineThickness");
        return card;
    }

    internal static Border Panel(View content, double padding, CornerRadius corners)
    {
        var panel = new Border { Padding = padding, Content = content, StrokeThickness = 0.7,
            StrokeShape = new RoundRectangle { CornerRadius = corners } };
        panel.SetDynamicResource(VisualElement.BackgroundProperty, "CardBackground");
        panel.SetDynamicResource(Border.StrokeProperty, "BorderBrush");
        return panel;
    }

    internal static Entry Entry(string placeholder, string? text = null, Keyboard? keyboard = null)
    {
        var entry = new Entry
        {
            Placeholder = Texts.Get(placeholder), Text = text, Keyboard = keyboard ?? Keyboard.Default,
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing
        };
        SemanticProperties.SetDescription(entry, entry.Placeholder);
        return entry;
    }

    internal static Editor Editor(string placeholder, string? text = null) =>
        new() { Placeholder = Texts.Get(placeholder), Text = text, AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 78 };

    internal Button Button(string caption, Func<Task> action, bool primary = false)
    {
        var button = new Button { Text = Texts.Get(caption), Command = new AsyncRelayCommand(() => GuardAsync(action)),
            MinimumHeightRequest = 48, FontSize = 17, Padding = new Thickness(14, 8),
            LineBreakMode = LineBreakMode.WordWrap };
        button.SetDynamicResource(Microsoft.Maui.Controls.Button.CornerRadiusProperty, "ButtonCornerRadius");
        if (primary)
            button.SetDynamicResource(VisualElement.BackgroundColorProperty, "PrimaryButtonBackground");
        else
        {
            button.BackgroundColor = Colors.Transparent;
            button.BorderWidth = 1;
            button.SetDynamicResource(Microsoft.Maui.Controls.Button.BorderColorProperty, "Outline");
        }
        button.SetDynamicResource(Microsoft.Maui.Controls.Button.TextColorProperty, primary ? "PrimaryButtonText" : "Text");
        button.SetDynamicResource(Microsoft.Maui.Controls.Button.FontFamilyProperty, "FontStrong");
        return button;
    }

    internal async Task GuardAsync(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (foreground() is { } page)
                await page.DisplayAlertAsync(Texts.Get("ActionFailed"), Texts.Error(error), Texts.Get("OK"));
        }
    }

    internal async Task<string?> PromptAsync(string title, string message, string? initial = null, Keyboard? keyboard = null) =>
        foreground() is { } page ? await page.DisplayPromptAsync(Texts.Get(title), Texts.Get(message),
            Texts.Get("Save"), Texts.Get("Cancel"), keyboard: keyboard, initialValue: initial ?? "") : null;

    internal async Task<bool> ConfirmAsync(string title, string message, string accept = "Confirm") =>
        foreground() is { } page && await page.DisplayAlertAsync(Texts.Get(title), Texts.Get(message),
            Texts.Get(accept), Texts.Get("Cancel"));

    internal async Task NoticeAsync(string title, string message)
    {
        if (foreground() is { } page)
            await page.DisplayAlertAsync(Texts.Get(title), Texts.Get(message), Texts.Get("OK"));
    }

    internal static Picker Picker<T>(string title, IEnumerable<T> values, Func<T, string> label, int selected = 0)
    {
        var picker = new Picker { Title = Texts.Get(title) };
        foreach (var value in values)
            picker.Items.Add(label(value));
        if (selected >= 0 && selected < picker.Items.Count)
            picker.SelectedIndex = selected;
        SemanticProperties.SetDescription(picker, picker.Title);
        return picker;
    }
}
