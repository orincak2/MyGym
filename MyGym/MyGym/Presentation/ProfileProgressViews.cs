using MyGym.Application;
using MyGym.Core;
using Microsoft.Maui.Controls.Shapes;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private static readonly string[] ProfileLayouts = ["Prehľad", "Sieň slávy", "Pod lupou", "Športová karta", "Symetria"];
    private static readonly TrophyGrade[] Grades = [TrophyGrade.Platinum, TrophyGrade.Gold, TrophyGrade.Silver, TrophyGrade.Bronze];

    private async Task<ProfileProgress?> ReadProgressAsync(CancellationToken ct)
    {
        try { return await workouts.GetProfileProgressAsync(ct); }
        catch (GymException ex) when (ex.Code is ErrorCode.NotConfigured or ErrorCode.Unavailable) { return null; }
    }

    private View ProgressHeader(Person person, ProfileProgress? actual)
    {
        var key = $"mygym.profile.layout.{person.Id:N}";
        var layout = Math.Clamp(Preferences.Default.Get(key, 0), 0, ProfileLayouts.Length - 1);
        var host = new ContentView();
        bool preview = false;
        Render();
        return host;

        async Task Choose()
        {
            if (Foreground() is not Page page) return;
            var options = ProfileLayouts.ToList();
#if DEBUG
            options.Add(preview ? "Späť na moje údaje" : "Náhľad s ukážkovými údajmi");
#endif
            var selected = await page.DisplayActionSheetAsync("Vzhľad profilu", "Zrušiť", null, options.ToArray());
            var index = selected is null ? -1 : options.IndexOf(selected);
            if (index < 0) return;
            if (index == ProfileLayouts.Length) preview = !preview;
            else { layout = index; Preferences.Default.Set(key, index); }
            Render();
        }

        void Render()
        {
            var progress = actual;
#if DEBUG
            if (preview) progress = ProfileExample(Rules.LocalDate(Now, Gym.TimeZoneId));
#endif
            var initials = string.Concat(person.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2)
                .Select(p => char.ToUpper(p[0], Texts.Slovak)));
            var monogram = CenterText(initials, 19, true);
            monogram.SetDynamicResource(Label.TextColorProperty, "OnAccent");
            var badge = new Border { WidthRequest = 50, HeightRequest = 50, Content = monogram, StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 25 } };
            badge.SetDynamicResource(VisualElement.BackgroundColorProperty, "Accent");
            var sub = preview ? "Ukážkové údaje" : Gym.Name;
            var name = SmallStack(2, Ui.Label(person.Name, 20, true), Ui.Label(sub, 13, muted: true));
            var identity = new Grid { ColumnDefinitions = [new(50), new(GridLength.Star), new(44), new(44)], ColumnSpacing = 9 };
            identity.Add(badge);
            identity.Add(name, 1);
            identity.Add(UI.IconButton("Layers", "Vzhľad profilu", Choose, true), 2);
            identity.Add(UI.IconButton("Filter", "Account", () => PushAsync(AccountPage()), true), 3);
            var stack = Ui.Stack(identity);
            stack.Spacing = 14;
            if (progress is null)
                stack.Add(Ui.Card(Ui.Label("Tréningové údaje sa nepodarilo načítať. Skús profil otvoriť neskôr.")));
            else
            {
                if (layout == 3)
                {
                    var metrics = Ui.Row(Stat(progress.Sessions.ToString(), "Tréningy"),
                        Stat(progress.Muscles.Sum(m => m.Exercises).ToString(), "Cviky za 3 mes."),
                        Stat(progress.Muscles.Sum(m => m.Sets).ToString(), "Série za 3 mes."));
                    stack.Add(metrics);
                }
                var body = BodySummary(progress, layout);
                var shelf = TrophySummary(progress, layout);
                if (layout is 1 or 3) { stack.Add(shelf); stack.Add(body); }
                else { stack.Add(body); stack.Add(shelf); }
            }
            host.Content = stack;
        }
    }

    private static VerticalStackLayout SmallStack(double gap, params View[] items)
    {
        var stack = Ui.Stack(items);
        stack.Spacing = gap;
        stack.VerticalOptions = LayoutOptions.Center;
        return stack;
    }

    private static Label CenterText(string text, double size, bool bold = false, bool muted = false)
    {
        var label = Ui.Label(text, size, bold, muted);
        label.HorizontalTextAlignment = TextAlignment.Center;
        label.VerticalTextAlignment = TextAlignment.Center;
        return label;
    }

    private static View Stat(string value, string subtitle) =>
        SmallStack(1, CenterText(value, 23, true), CenterText(subtitle, 12, muted: true));

    private static Grid ProfileLine(View left, View right)
    {
        left.VerticalOptions = right.VerticalOptions = LayoutOptions.Center;
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 6 };
        grid.Add(left); grid.Add(right, 1);
        return grid;
    }

    private static Color FrequencyColor(TrainingFrequency state) => Color.FromArgb(state switch
    {
        TrainingFrequency.Regular => "#22C77C",
        TrainingFrequency.Occasional => "#FF9D29",
        TrainingFrequency.Inactive => "#F34352",
        _ => "#93939D"
    });
    private static string FrequencyText(TrainingFrequency state) => state switch
    {
        TrainingFrequency.Regular => "Pravidelne", TrainingFrequency.Occasional => "S výpadkami",
        TrainingFrequency.Inactive => "Bez cviku", _ => "Bez údajov"
    };
    private static BoxView FrequencyDot(TrainingFrequency state) => new()
    {
        Color = FrequencyColor(state), CornerRadius = 6, WidthRequest = 9, HeightRequest = 9, VerticalOptions = LayoutOptions.Center
    };

    private static View FrequencyLegend()
    {
        var legend = new HorizontalStackLayout { Spacing = 11, HorizontalOptions = LayoutOptions.Center };
        foreach (var state in new[] { TrainingFrequency.Regular, TrainingFrequency.Occasional, TrainingFrequency.Inactive })
            legend.Add(new HorizontalStackLayout { Spacing = 5, Children = { FrequencyDot(state), Ui.Label(FrequencyText(state), 12) } });
        return legend;
    }

    private View BodySummary(ProfileProgress data, int layout)
    {
        var colors = data.Muscles.ToDictionary(m => m.Group, m => FrequencyColor(m.Frequency));
        var title = ProfileLine(Ui.Label("Svalové partie", 20, true),
            new HorizontalStackLayout { Spacing = 6, Children = { Ui.Label("3 mesiace", 13, muted: true), Ui.Icon("Next", 13, "Muted") } });
        var list = new VerticalStackLayout { Spacing = layout == 2 ? 10 : 9, VerticalOptions = LayoutOptions.Center };
        var max = Math.Max(1, data.Muscles.Max(m => m.Exercises));
        foreach (var m in data.Muscles)
        {
            var text = new HorizontalStackLayout { Spacing = 7, Children = { FrequencyDot(m.Frequency), Ui.Label(m.Group, 13) } };
            var line = ProfileLine(text, Ui.Label($"{m.Exercises}×", 13, true));
            list.Add(layout == 2 ? SmallStack(4, line, Gauge(m.Exercises / (double)max, FrequencyColor(m.Frequency), 4)) : line);
        }
        var content = SmallStack(12, title);
        if (layout == 3)
        {
            var pair = new HorizontalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.Center };
            pair.Add(new MuscleMap(false, colors, 190)); pair.Add(new MuscleMap(true, colors, 190));
            var counts = SmallStack(12);
            foreach (var state in data.Muscles.Select(m => m.Frequency).Distinct().OrderDescending())
            {
                var label = new HorizontalStackLayout { Spacing = 6, Children = { FrequencyDot(state), Ui.Label(FrequencyText(state), 12, true) } };
                var names = string.Join(", ", data.Muscles.Where(m => m.Frequency == state).Select(m => m.Group));
                counts.Add(SmallStack(2, label, Ui.Label(names, 13, muted: true)));
            }
            var row = new Grid { ColumnDefinitions = [new(166), new(GridLength.Star)], ColumnSpacing = 12 };
            row.Add(pair); row.Add(counts, 1);
            content.Add(row);
            return UI.Tap(Ui.Card(content), "Svalové partie a počty cvikov za 3 mesiace", () => PushAsync(MusclePage(data)));
        }
        if (layout == 1)
        {
            var pair = new HorizontalStackLayout { Spacing = 26, HorizontalOptions = LayoutOptions.Center };
            pair.Add(new MuscleMap(false, colors, 205)); pair.Add(new MuscleMap(true, colors, 205));
            content.Add(pair);
            var top = data.Muscles.OrderByDescending(m => m.Exercises).First();
            content.Add(CenterText(top.Exercises > 0 ? $"Najčastejšie · {top.Group}  {top.Exercises}×" : "Zatiaľ bez cvikov", 14, true));
        }
        else
        {
            var figures = new Grid { ColumnSpacing = 10 };
            if (layout == 4)
            {
                figures.ColumnDefinitions = [new(87), new(GridLength.Star), new(87)];
                figures.Add(new MuscleMap(false, colors, 204));
                figures.Add(list, 1);
                figures.Add(new MuscleMap(true, colors, 204), 2);
            }
            else if (layout == 2)
            {
                figures.ColumnDefinitions = [new(113), new(GridLength.Star)];
                figures.Add(new MuscleMap(false, colors, 262));
                figures.Add(list, 1);
            }
            else
            {
                figures.ColumnDefinitions = [new(82), new(82), new(GridLength.Star)];
                figures.Add(new MuscleMap(false, colors, 193));
                figures.Add(new MuscleMap(true, colors, 193), 1);
                figures.Add(list, 2);
            }
            content.Add(figures);
        }
        content.Add(data.Sessions == 0 ? CenterText("Po prvom tréningu sa mapa vyfarbí.", 13, muted: true) : FrequencyLegend());
        return UI.Tap(Ui.Card(content), "Svalové partie za posledné tri mesiace. Počty cvikov a sérií.",
            () => PushAsync(MusclePage(data)));
    }

    private FeaturePage MusclePage(ProfileProgress data) => StaticPage("Svalové partie", () =>
    {
        var colors = data.Muscles.ToDictionary(m => m.Group, m => FrequencyColor(m.Frequency));
        var body = Ui.Stack(Ui.Label("Svalové partie", 28, true),
            Ui.Card(SmallStack(12, Ui.Row(new MuscleMap(false, colors, 246), new MuscleMap(true, colors, 246)), FrequencyLegend())),
            Ui.Label("Za posledné 3 mesiace sa každý cvik počíta raz za tréning. Rozcvičky sa nerátajú.", 15),
            Ui.Label("Zelená znamená tréning v aspoň 3 zo 4 posledných týždňov bez preskočeného cviku na danú partiu. Oranžová označuje menej častý tréning alebo preskočený cvik. Červená znamená tri mesiace bez cviku.", 14, muted: true));
        foreach (var m in data.Muscles)
        {
            var header = new HorizontalStackLayout { Spacing = 8, Children = { FrequencyDot(m.Frequency), Ui.Label(m.Group, 17, true) } };
            var details = SmallStack(7, ProfileLine(header, Ui.Label(FrequencyText(m.Frequency), 13, muted: true)),
                Ui.Label($"Cviky  {m.Exercises}     Série  {m.Sets}     Týždne  {m.ActiveWeeks}/4", 14, true),
                Ui.Label(m.LastSession is DateOnly day ? $"Naposledy {day:d. M. yyyy}" : "Zatiaľ bez záznamu", 13, muted: true));
            if (m.Skipped > 0) details.Add(Ui.Label($"Preskočené cviky za 4 týždne · {m.Skipped}", 14));
            foreach (var exercise in m.ExerciseNames) details.Add(Ui.Label(exercise, 14));
            body.Add(Ui.Card(details));
        }
        return body;
    });

    private static View Gauge(double fraction, Color? color = null, double height = 6)
    {
        var grid = new Grid { HeightRequest = height };
        var track = new BoxView { CornerRadius = 4, Opacity = .23 };
        track.SetDynamicResource(BoxView.ColorProperty, "Muted");
        grid.Add(track);
        if (fraction <= 0) return grid;
        var filled = new BoxView { CornerRadius = 4, HorizontalOptions = LayoutOptions.Start };
        if (color is null) filled.SetDynamicResource(BoxView.ColorProperty, "Accent");
        else filled.Color = color;
        grid.SizeChanged += (_, _) => filled.WidthRequest = Math.Max(0, grid.Width * Math.Min(fraction, 1));
        grid.Add(filled);
        return grid;
    }

    private static int Earned(ProfileProgress data) => data.Trophies.Count(t => t.EarnedOn.HasValue);
    private static string GradeName(TrophyGrade grade) => grade switch
    {
        TrophyGrade.Platinum => "Platina", TrophyGrade.Gold => "Zlato", TrophyGrade.Silver => "Striebro", _ => "Bronz"
    };

    private static View TrophyCounts(ProfileProgress data, bool compact)
    {
        return Ui.Row(Grades.Select(grade =>
        {
            var count = data.Trophies.Count(t => t.Grade == grade && t.EarnedOn.HasValue);
            if (compact) return (View)new HorizontalStackLayout { Spacing = 5, HorizontalOptions = LayoutOptions.Center,
                Children = { new TrophyIcon(grade, 27), CenterText(count.ToString(), 16, true) } };
            return SmallStack(1, new TrophyIcon(grade, 37), CenterText(count.ToString(), 17, true),
                CenterText(GradeName(grade), 12, muted: true));
        }).ToArray());
    }

    private View TrophySummary(ProfileProgress data, int layout)
    {
        var total = data.Trophies.Length;
        var earned = Earned(data);
        var ratio = earned / (double)total;
        var count = $"{earned} / {total}";
        var percent = $"{ratio * 100:0} %";
        var title = ProfileLine(Ui.Label("Trofeje", 20, true), Ui.Icon("Next", 15, "Muted"));
        var content = SmallStack(11, title);
        if (layout == 2)
        {
            var ring = new Grid { WidthRequest = 78, HeightRequest = 78 };
            ring.Add(new RestRing { WidthRequest = 78, HeightRequest = 78, Progress = ratio });
            ring.Add(CenterText(percent, 16, true));
            var row = new Grid { ColumnDefinitions = [new(78), new(GridLength.Star)], ColumnSpacing = 12 };
            row.Add(ring);
            row.Add(SmallStack(8, CenterText($"Získané  {count}", 15, true), TrophyCounts(data, true)), 1);
            content.Add(row);
        }
        else
        {
            var line = ProfileLine(Ui.Label(count, 17, true), Ui.Label(percent, 16, true));
            content.Add(SmallStack(6, line, Gauge(ratio)));
            content.Add(TrophyCounts(data, layout is 1 or 3));
        }
        if (layout is 0 or 1 or 4)
        {
            var latest = data.Trophies.Where(t => t.EarnedOn.HasValue).OrderByDescending(t => t.EarnedOn)
                .ThenByDescending(t => t.Grade).FirstOrDefault();
            var next = data.Trophies.Where(t => t.EarnedOn is null && t.Grade != TrophyGrade.Platinum)
                .OrderByDescending(t => t.Value / t.Target).FirstOrDefault();
            var featured = layout == 4 ? next ?? latest : latest ?? next;
            if (featured is not null)
            {
                var last = featured.EarnedOn.HasValue;
                var icon = new TrophyIcon(featured.Grade, layout == 1 ? 52 : 35);
                var text = SmallStack(2, Ui.Label(last ? "Posledná trofej" : "Najbližšia trofej", 12, muted: true),
                    Ui.Label(featured.Title, 16, true));
                var strip = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 10 };
                strip.Add(icon); strip.Add(text, 1);
                var info = Ui.Label(last ? $"{featured.EarnedOn:d. M.}" : TrophyValue(featured), 13, muted: true);
                info.VerticalOptions = LayoutOptions.Center;
                strip.Add(info, 2); content.Add(strip);
            }
        }
        return UI.Tap(Ui.Card(content), $"Trofeje, {count}, {percent}. Otvoriť zbierku.", () => PushAsync(TrophyPage(data)));
    }
}
