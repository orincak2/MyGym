using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private static View HomeAnnouncement(GymAnnouncement announcement)
    {
        const double bannerHeight = 132;
        var title = Ui.Label(announcement.Title, 20, true);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        var text = Ui.Stack(title);
        text.Spacing = 5;
        text.VerticalOptions = LayoutOptions.Center;
        var message = string.IsNullOrWhiteSpace(announcement.Message) ? null : Ui.Label(announcement.Message, 15);
        if (message is not null)
            text.Add(message);

        if (!Uri.TryCreate(announcement.ImageUrl, UriKind.Absolute, out var address))
        {
            text.Insert(0, Ui.Label("GymAnnouncement", 12, muted: true));
            return Ui.Card(text, outlined: false);
        }

        var artwork = new Image
        {
            Source = new UriImageSource { Uri = address, CacheValidity = TimeSpan.FromMinutes(15) },
            Aspect = announcement.ImageOnly ? Aspect.Fill : Aspect.AspectFill,
            HeightRequest = bannerHeight
        };
        Ui.Decoration(artwork);
        text.Padding = new Thickness(16, 12);
        var banner = new Grid { MinimumHeightRequest = bannerHeight };
        if (announcement.ImageOnly)
        {
            banner.Add(text);
            banner.Add(artwork);
            Ui.Decoration(text);
            SemanticProperties.SetDescription(banner, string.Join(". ", text.Children.OfType<Label>().Select(label => label.Text)));
            AutomationProperties.SetIsInAccessibleTree(banner, true);
        }
        else
        {
            title.RemoveDynamicResource(Label.TextColorProperty);
            title.TextColor = Colors.White;
            if (message is not null)
            {
                message.RemoveDynamicResource(Label.TextColorProperty);
                message.TextColor = Color.FromArgb("#F4F4F4");
            }
            var shadeColor = Color.FromArgb("#1C1C1E");
            var shade = new BoxView
            {
                Background = new LinearGradientBrush(new GradientStopCollection
                {
                    new(shadeColor.WithAlpha(.70f), 0), new(shadeColor.WithAlpha(.65f), .59f),
                    new(shadeColor.WithAlpha(0f), .84f)
                }, new Point(0, .5), new Point(1, .5))
            };
            Ui.Decoration(shade);
            var caption = new Grid { ColumnDefinitions = [new(new GridLength(2, GridUnitType.Star)), new(GridLength.Star)] };
            caption.Add(text);
            banner.Add(artwork);
            banner.Add(shade);
            banner.Add(caption);
        }
        return Ui.Card(banner, 0, outlined: false);
    }
}
