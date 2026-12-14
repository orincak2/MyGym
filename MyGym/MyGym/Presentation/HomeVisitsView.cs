using Microsoft.Maui.Controls.Shapes;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private bool? _showMonthlyVisits;

    private View HomeVisitsCard(Gym gym, Visit[] visitsInGym)
    {
        var details = new ContentView();
        var showMonthly = _showMonthlyVisits ?? (mode.PreviewNow is not null);
        var toggle = UI.PillSegments("Week", "Month", showMonthly, monthly =>
        {
            RenderPeriod(monthly);
            return Task.CompletedTask;
        }, compact: true);

        var heading = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        var title = Ui.Label("Visits", 19, true);
        title.VerticalOptions = LayoutOptions.Center;
        heading.Add(title);
        heading.Add(toggle, 1);

        var content = Ui.Stack(heading, details);
        content.Spacing = 12;
        RenderPeriod(showMonthly);
        return Ui.Card(content, outlined: false);

        void RenderPeriod(bool monthly)
        {
            _showMonthlyVisits = monthly;
            var today = Rules.LocalDate(Now, gym.TimeZoneId);
            var buckets = Metrics.VisitBuckets(visitsInGym, today, gym.TimeZoneId, monthly);
            var dateRange = monthly ? today.ToString("MMMM yyyy", Texts.Slovak)
                : $"{buckets[0].Start:d. M.} – {buckets[^1].End:d. M.}";
            var count = monthly ? buckets.Sum(bucket => bucket.Days) : buckets.Sum(bucket => bucket.Entries);
            var countText = VisitCountCaption(count, monthly);
            var summary = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
            summary.Add(Ui.Label(dateRange, 13, muted: true));
            summary.Add(Ui.Label(countText, 13, true), 1);

            var chart = monthly ? Ui.Row(buckets.Select(MonthVisitColumn).ToArray())
                : Ui.Row(buckets.Select(day => WeekVisitTile(day, today)).ToArray());
            chart.ColumnSpacing = monthly ? 6 : 5;
            var body = Ui.Stack(summary, chart);
            body.Spacing = 10;

            var bucketSummary = string.Join(". ", buckets.Select(bucket => monthly
                ? $"{VisitBucketRange(bucket)}, {VisitCountCaption(bucket.Days, days: true)}"
                : WeekVisitCaption(bucket, today)));
            UI.Tap(body, $"{dateRange}, {countText}. {bucketSummary}", () => SelectTabAsync(MainTab.Calendar));
            SemanticProperties.SetHint(body, Texts.Get("OpenVisitCalendar"));
            details.Content = body;
        }
    }

    private static View WeekVisitTile(VisitBucket day, DateOnly today)
    {
        const double markSize = 15;
        var isToday = day.Start == today;
        var weekday = Ui.Label(ShortDayName(day.Start.DayOfWeek), 11, bold: isToday, muted: !isToday);
        weekday.HorizontalTextAlignment = TextAlignment.Center;
        var status = WeekVisitStatus(day, today);
        var content = new Grid
        {
            RowDefinitions = [new(GridLength.Auto), new(markSize)],
            RowSpacing = 3, VerticalOptions = LayoutOptions.Center
        };
        content.Add(weekday);
        if (status is bool visited)
            content.Add(Ui.Icon(visited ? "Check" : "Close", markSize, visited ? "Accent" : "Muted"), 0, 1);
        var tile = new Border
        {
            Content = content,
            Padding = new Thickness(0, 4), MinimumHeightRequest = 49, StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 }
        };
        tile.SetDynamicResource(VisualElement.BackgroundColorProperty, status == true ? "Selection" : "Raised");
        return tile;
    }

    private static bool? WeekVisitStatus(VisitBucket day, DateOnly today)
    {
        if (day.Entries > 0)
            return true;
        return day.Start < today ? false : null;
    }

    private static string WeekVisitCaption(VisitBucket day, DateOnly today)
    {
        var name = Texts.Slovak.DateTimeFormat.GetDayName(day.Start.DayOfWeek);
        return WeekVisitStatus(day, today) is bool visited
            ? $"{name}, {Texts.Get(visited ? "VisitDayPresent" : "VisitDayAbsent")}"
            : name;
    }

    private static View MonthVisitColumn(VisitBucket bucket)
    {
        const int maximumHeight = 56;
        var count = Ui.Label(bucket.Days.ToString(Texts.Slovak), 13, true, muted: bucket.Days == 0);
        count.HorizontalTextAlignment = TextAlignment.Center;
        var range = Ui.Label(VisitBucketRange(bucket), 11, muted: true);
        range.HorizontalTextAlignment = TextAlignment.Center;
        var track = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 7 } };
        track.SetDynamicResource(VisualElement.BackgroundColorProperty, "Raised");
        var column = new Grid { HeightRequest = maximumHeight, Margin = new Thickness(7, 0), Children = { track } };
        if (bucket.Days > 0)
        {
            var bar = new Border
            {
                HeightRequest = maximumHeight * bucket.Days / 7.0, VerticalOptions = LayoutOptions.End,
                StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 7 }
            };
            bar.SetDynamicResource(VisualElement.BackgroundColorProperty, "Accent");
            column.Add(bar);
        }
        return new VerticalStackLayout { Spacing = 4, Children = { count, column, range } };
    }

    private static string VisitBucketRange(VisitBucket bucket) => $"{bucket.Start.Day}–{bucket.End.Day}";

    private static string VisitCountCaption(int count, bool days)
    {
        var key = (days, count) switch
        {
            (true, 1) => "VisitDaysOne",
            (true, >= 2 and <= 4) => "VisitDaysFew",
            (true, _) => "VisitDaysMany",
            (false, 1) => "VisitCountOne",
            (false, >= 2 and <= 4) => "VisitCountFew",
            _ => "VisitCountMany"
        };
        return string.Format(Texts.Slovak, Texts.Get(key), count);
    }
}
