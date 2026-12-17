using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Infrastructure.Tests;

public sealed class CatalogBrowserTests
{
    [Fact]
    public async Task Every_catalogue_exercise_has_short_steps_and_drawable_muscle_targets()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        var all = await CatalogBrowser.ReadPagesAsync(f.Service, new(DemoSeed.Century, Scope: CatalogScope.All), ct);
        Assert.Equal(255, all.Select(e => e.Exercise.Description).Distinct().Count());
        foreach (var item in all)
        {
            var exercise = item.Exercise;
            Assert.InRange(exercise.Steps.Length, 4, 5);
            Assert.All(exercise.Steps, step => Assert.InRange(step.Length, 1, 90));
            var targets = ExerciseGuide.Muscles(exercise);
            Assert.NotEmpty(targets);
            Assert.All(targets, t => Assert.Contains(t.Group, new[] { "Brucho", "Nohy", "Ruky", "Ramená", "Chrbát", "Hrudník", "Krk" }));
            if (exercise.Scheme != MeasurementScheme.Cardio)
                Assert.Equal(exercise.Focus, targets.Select(t => t.Focus));
        }
        var detail = await f.Service.GetExerciseAsync(DemoSeed.Century, (await f.Option("0739")).ExerciseId, ct);
        var machine = Assert.Single(detail.Options);
        Assert.Equal("press", Assert.Single(machine.Components).ImageKey);
        Assert.Equal(new[] { "Opierka", "Doraz" }, ExerciseGuide.Settings(detail.Exercise, machine));
        Assert.Empty(ExerciseGuide.Settings(detail.Exercise, null));
        Assert.Equal("Nohy · Predná strana stehien", ExerciseGuide.Subtitle(detail.Exercise));
        var muscles = ExerciseGuide.Muscles(detail.Exercise);
        Assert.False(muscles[0].Back);
        Assert.True(muscles[1].Back);
    }

    [Fact]
    public async Task Member_sees_two_distinct_recent_exercises_from_the_selected_gym_in_order()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        var browser = await CatalogBrowser.LoadAsync(f.Service, DemoSeed.Century, null, ct);
        var results = browser.Results(browser.Filter("", false), new(), false);
        var history = await f.Service.GetHistoryAsync(new(DemoSeed.Member, DemoSeed.Century, Limit: 20), ct);
        var recent = CatalogBrowser.Recent(results, history);
        Assert.Equal(new[] { (await f.Option("0739")).ExerciseId, (await f.Option("0043")).ExerciseId },
            recent.Select(r => r.Exercise.Item.Exercise.Id));
    }

    [Fact]
    public async Task Index_includes_later_pages_and_equipment_counts_match_the_actual_details()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        var gym = DemoSeed.Century;
        var browser = await CatalogBrowser.LoadAsync(f.Service, gym, null, ct);
        var all = browser.Filter("", false);
        Assert.Equal(255, all.Rows.Length);
        var strength = browser.Results(all, new(), false);
        Assert.Equal(235, strength.Length);
        var headings = strength.Where((r, i) => i == 0 || r.Letter != strength[i - 1].Letter).Select(r => r.Letter).ToArray();
        Assert.Equal(headings.Distinct(), headings);
        var cardio = browser.Results(all, new(Cardio: true), false);
        Assert.Equal(20, cardio.Length);
        Assert.True(Array.FindIndex(cardio, r => r.Letter == "Ch") > Array.FindIndex(cardio, r => r.Letter == "H"));
        Assert.Equal(cardio.Reverse(), browser.Results(all, new(Cardio: true), true));
        foreach (var equipment in all.Equipment)
        {
            var selection = new CatalogSelection(Cardio: null, EquipmentId: equipment.Id);
            var expected = await CatalogBrowser.ReadPagesAsync(f.Service, new(gym, Scope: CatalogScope.All,
                Availability: Availability.Available, EquipmentId: equipment.Id), ct);
            var results = browser.Results(all, selection, false);
            Assert.Equal(expected.Length, all.Count(selection));
            Assert.Equal(expected.Select(i => i.Exercise.Id).Order(), results.Select(r => r.Item.Exercise.Id).Order());
        }
    }

    [Fact]
    public async Task Search_favorite_and_body_part_intersect_for_sheet_and_list_in_both_directions()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        var browser = await CatalogBrowser.LoadAsync(f.Service, DemoSeed.Century, null, ct);
        var filtered = browser.Filter("  HLAVOU nadol ", false);
        var selected = new CatalogSelection(Group: "Hrudník", Focus: "Dolná časť");
        var matches = browser.Results(filtered, selected, false);
        Assert.NotEmpty(matches);
        Assert.Equal(filtered.Count(selected), matches.Length);
        Assert.Equal(matches.Reverse(), browser.Results(filtered, selected, true));
        Assert.True(CatalogBrowser.Matches("Veľká činka", "velka cinka"));
        foreach (var match in matches) browser.SetFavorite(match.Item.Exercise.Id, false);
        var id = matches[0].Item.Exercise.Id;
        browser.SetFavorite(id, true);
        var favorites = browser.Filter("hlavou nadol", true);
        Assert.Equal(1, favorites.Count(selected));
        Assert.Equal(id, Assert.Single(browser.Results(favorites, selected, false)).Item.Exercise.Id);
        browser.SetFavorite(id, false);
        Assert.Equal(0, browser.Filter("hlavou nadol", true).Count(selected));
    }

    [Fact]
    public async Task Recents_use_last_performed_set_not_planned_option_and_exclude_exercises_already_added()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var first = await f.Option("0739");
        var alternative = await f.Option("0043");
        var ct = TestContext.Current.CancellationToken;
        var browser = await CatalogBrowser.LoadAsync(f.Service, DemoSeed.Century,
            new HashSet<Guid> { first.ExerciseId }, ct);
        var data = browser.Filter("", false);
        var results = browser.Results(data, new(), false);
        Assert.Equal(234, results.Length);
        Assert.DoesNotContain(data.Rows, row => row.ExerciseId == first.ExerciseId);
        Assert.Empty(CatalogBrowser.Recent(results, []));
        PerformedSet Set(OptionSnapshot option, int reps) => new(Guid.NewGuid(), Guid.NewGuid(), first.ExerciseId,
            option, 1, new(new(Reps: reps), SetKind.Work, Side.Both));
        Workout Day(int day, params PerformedSet[] sets) => new(Guid.NewGuid(), DemoSeed.Member, DemoSeed.Member,
            DemoSeed.Century, "Demo", "Europe/Bratislava", "Test", new DateOnly(2026, 12, day),
            null, null, null, [], sets, null, 1);
        var latest = Set(alternative, 7);
        var recent = Assert.Single(CatalogBrowser.Recent(results,
            [Day(8, Set(alternative, 8)), Day(13, Set(alternative, 10), latest, Set(first, 9))]));
        Assert.Equal(latest.Id, recent.Set.Id);
        Assert.Equal(alternative.ExerciseId, recent.Exercise.Item.Exercise.Id);
        Assert.Equal(13, recent.Date.Day);
    }
}
