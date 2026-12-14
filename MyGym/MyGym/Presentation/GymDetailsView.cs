using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private Task ShowGymSheetAsync(View? opener = null)
    {
        if (Foreground() is not FeaturePage { HasPanel: false } host)
            return Task.CompletedTask;

        var gym = Gym;
        var status = GymHoursLabel();
        var title = GymSheetTitle(gym, status);
        var schedule = Ui.Stack(Ui.Label("GymOpeningHours", 20, true), WeeklyOpeningHours(gym, Rules.LocalDate(Now, gym.TimeZoneId)));
        schedule.Spacing = 6;
        var body = Ui.Stack(schedule, DetailRow("Location", "GymAddress", gym.Address));

        var mapAddress = new Uri("https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(gym.Address));
        var actions = Ui.Stack(UI.Button("OpenInMaps", () => Browser.Default.OpenAsync(mapAddress, BrowserLaunchMode.External), true),
            UI.OutlineButton("ChangeGym", async () => { host.DismissSheet(); await PushAsync(GymPickerPage()); }));
        actions.Spacing = 8;

        var timer = title.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMinutes(1);
        timer.Tick += (_, _) => RefreshStatus();
        title.Loaded += (_, _) => { RefreshStatus(); timer.Start(); };
        title.Unloaded += (_, _) => timer.Stop();
        RefreshStatus();
        host.ShowSheet(title, body, actions, opener, style: SheetStyle.Detail);
        return Task.CompletedTask;

        void RefreshStatus()
        {
            var text = GymOpeningStatus(gym, LocalTime(Now, gym.TimeZoneId));
            status.IsVisible = text is not null;
            status.Text = text;
        }
    }

    private static View WeeklyOpeningHours(Gym gym, DateOnly today)
    {
        var daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
        var monday = today.AddDays(-daysSinceMonday);
        var days = Enumerable.Range(0, 7).Select(monday.AddDays).ToArray();
        var week = days.Select(day => Rules.OpeningHoursOn(gym, day)).ToArray();
        if (week[0] is null)
            return Ui.Label("GymHoursUnavailable", 14, muted: true);

        var hours = week.Select(OpeningHoursCaption).ToArray();
        var rows = new VerticalStackLayout();
        for (var start = 0; start < days.Length;)
        {
            var end = start;
            while (end < 4 && hours[end + 1] == hours[start])
                end++;

            var range = ShortDayName(days[start].DayOfWeek);
            if (end > start)
                range += $" – {ShortDayName(days[end].DayOfWeek)}";
            var row = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)],
                ColumnSpacing = 14, Padding = new Thickness(0, 7) };
            row.Add(Ui.Label(range, 15, true));
            var interval = Ui.Label(hours[start], 15, true);
            interval.HorizontalTextAlignment = TextAlignment.End;
            row.Add(interval, 1);
            rows.Add(row);
            var separator = Ui.Divider();
            separator.Margin = 0;
            rows.Add(separator);
            start = end + 1;
        }
        return rows;
    }

    private static string? GymOpeningStatus(Gym gym, DateTimeOffset local)
    {
        var hours = Rules.OpeningHoursOn(gym, DateOnly.FromDateTime(local.DateTime));
        if (hours is null)
            return null;

        var minute = local.TimeOfDay.TotalMinutes;
        var current = hours.FirstOrDefault(interval => interval.StartMinute <= minute && minute < interval.EndMinute);
        if (current is { StartMinute: 0, EndMinute: 1440 })
            return Texts.Get("GymOpenAllDay");
        if (current is not null)
            return string.Format(Texts.Slovak, Texts.Get("GymOpenUntil"), GymHour(current.EndMinute));

        var next = hours.FirstOrDefault(interval => interval.StartMinute > minute);
        return next is null ? Texts.Get("GymClosedToday") :
            string.Format(Texts.Slovak, Texts.Get("GymOpensAt"), GymHour(next.StartMinute));
    }
}
