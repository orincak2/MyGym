using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private async Task ShowAwardsAsync(WorkoutDraft draft)
    {
        if (_session?.Person.Id != draft.OwnerId) return;
        try
        {
            var progress = await workouts.GetProfileProgressAsync();
            if (_session?.Person.Id != draft.OwnerId) return;
            var awards = progress.Trophies.Where(t => t.WorkoutId == draft.Id).OrderByDescending(t => t.Grade).ToArray();
            if (awards.Length > 0)
                await UI.NoticeAsync(awards.Length == 1 ? "Nová trofej!" : "Nové trofeje!",
                    string.Join("\n", awards.Select(t => $"{GradeName(t.Grade)} · {t.Title}")));
        }
        // Uloženie tréningu už prebehlo, pri výpadku sa trofeje zobrazia v profile.
        catch (Exception ex) when (ex is GymException or OperationCanceledException or HttpRequestException) { }
    }

    private static string TrophyValue(Trophy t)
    {
        var value = decimal.Floor(Math.Min(t.Target, t.Value) * 10) / 10;
        return $"{value.ToString("#,0.#", Texts.Slovak)} / {t.Target.ToString("N0", Texts.Slovak)} {t.Unit}".Trim();
    }

    private static string Rarity(decimal percent) => percent switch
    {
        < 5 => "Mimoriadne vzácna", < 15 => "Veľmi vzácna", < 50 => "Vzácna", _ => "Bežná"
    };

    private FeaturePage TrophyPage(ProfileProgress data) => StaticPage("Trofeje", () =>
    {
        var earned = Earned(data);
        var all = data.Trophies.Length;
        var body = Ui.Stack(Ui.Label("Trofeje", 30, true),
            Ui.Card(SmallStack(12, ProfileLine(Ui.Label($"Získané  {earned} / {all}", 18, true),
                Ui.Label($"{100 * earned / all} %", 18, true)), Gauge(earned / (double)all), TrophyCounts(data, false))));
        var options = new[] { "Všetky triedy", "Platina", "Zlato", "Striebro", "Bronz" };
        var states = new[] { "Všetky trofeje", "Získané", "Nezískané" };
        var grade = Ui.Picker("Trieda", options, x => x);
        var state = Ui.Picker("Stav", states, x => x);
        var list = Ui.Stack();
        body.Add(Ui.Row(state, grade));
        body.Add(list);
        var limit = 10;
        grade.SelectedIndexChanged += (_, _) => { limit = 10; Render(); };
        state.SelectedIndexChanged += (_, _) => { limit = 10; Render(); };
        Render();
        body.Add(Ui.Label("Postup zbierky je podiel získaných trofejí. Trofeje sa prepočítajú aj po oprave tréningu.", 14, muted: true));
        body.Add(Ui.Label(data.Trophies.Any(t => t.CommunityPercent.HasValue)
            ? "Vzácnosť ukazuje, aké percento cvičiacich s tréningom získalo túto trofej."
            : "Vzácnosť zobrazíme, keď bude mať aspoň 10 účtov dokončený tréning s pracovnou sériou.", 14, muted: true));
        return body;

        void Render()
        {
            list.Clear();
            var matches = data.Trophies.Where(t =>
                    (grade.SelectedIndex <= 0 || t.Grade == Grades[grade.SelectedIndex - 1]) &&
                    (state.SelectedIndex <= 0 || t.EarnedOn.HasValue == (state.SelectedIndex == 1)))
                .OrderByDescending(t => t.EarnedOn)
                .ThenByDescending(t => t.EarnedOn is null ? t.Value / t.Target : 1)
                .ThenByDescending(t => t.Grade).ToArray();
            if (matches.Length == 0) list.Add(Ui.Label("S týmto filtrom tu zatiaľ nič nie je.", muted: true));
            foreach (var t in matches.Take(limit))
            {
                var won = t.EarnedOn.HasValue;
                var icon = new TrophyIcon(t.Grade, 41) { Opacity = won ? 1 : .48 };
                var header = new Grid { ColumnDefinitions = [new(44), new(GridLength.Star)], ColumnSpacing = 10 };
                header.Add(icon);
                header.Add(SmallStack(2, Ui.Label(t.Title, 17, true),
                    Ui.Label($"{GradeName(t.Grade)}  ·  {(won ? t.EarnedOn!.Value.ToString("d. M. yyyy") : "Nezískaná")}", 13, muted: true)), 1);
                var ratio = Math.Min(1, t.Value / t.Target);
                var panel = SmallStack(9, header, Ui.Label(t.Description, 14),
                    ProfileLine(Ui.Label(TrophyValue(t), 13, true), Ui.Label($"{decimal.Floor(100 * ratio)} %", 13, true)),
                    Gauge((double)ratio, won ? FrequencyColor(TrainingFrequency.Regular) : null, 5));
                if (t.CommunityPercent is decimal rarity)
                    panel.Add(Ui.Label($"{Rarity(rarity)}  ·  získalo {rarity.ToString("0.#", Texts.Slovak)} % cvičiacich", 12, muted: true));
                list.Add(Ui.Card(panel));
            }
            if (matches.Length > limit)
                list.Add(UI.OutlineButton($"Zobraziť ďalšie ({matches.Length - limit})", () =>
                {
                    limit += 10; Render(); return Task.CompletedTask;
                }));
        }
    });
}
