using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Infrastructure.Tests;

public sealed class CatalogFilterTests
{
    private static readonly Guid Gym = DemoSeed.Century;

    [Fact]
    public async Task Archived_decline_bench_removes_only_the_related_options_and_preserves_all_catalog_lookup()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var f = new DemoFixture();
        await f.Login("spravca");
        var inventory = await f.Service.GetEquipmentAsync(Gym, ct);
        var bar = inventory.Single(e => e.Name == "Veľká činka");
        var bench = inventory.Single(e => e.Name == "Lavička so záporným sklonom");
        await f.Service.SaveEquipmentAsync(new(bench.Id, Gym, bench.Name, bench.Kind, bench.Unit, bench.Settings, true, bench.Version), ct);
        var index = await f.Service.GetCatalogFiltersAsync(Gym, "", false, ct);
        var lower = new CatalogSelection(false, "Hrudník", "Dolná časť", bar.Id);
        Assert.Equal(0, index.Count(lower));
        Assert.Equal(2, index.Count(lower with { AvailableOnly = false }));
        Assert.Equal(2, index.Count(lower with { Focus = "Horná časť" }));
        Assert.DoesNotContain(index.EquipmentFor(lower), item => item.Id == bar.Id);
        Assert.DoesNotContain(index.EquipmentFor(lower with { AvailableOnly = false }), item => item.Id == bench.Id);
    }

    [Fact]
    public async Task Restricted_gym_does_not_expose_filter_metadata()
    {
        await using var f = new DemoFixture();
        await f.Login("caka");
        var error = await Assert.ThrowsAsync<GymException>(() => f.Service.GetCatalogFiltersAsync(
            DemoSeed.North, "", false, TestContext.Current.CancellationToken));
        Assert.Equal(ErrorCode.Forbidden, error.Code);
    }

    [Fact]
    public async Task Entire_catalog_is_reachable_through_the_correct_focus_and_each_equipment_choice()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        var index = await f.Service.GetCatalogFiltersAsync(Gym, "", false, ct);
        Assert.Equal(255, index.Rows.DistinctBy(r => r.ExerciseId).Count());
        Assert.Equal(235, index.Count(new()));
        Assert.Equal(20, index.Count(new(true)));
        Assert.All(index.Rows, r =>
        {
            Assert.NotEmpty(r.Focus);
            Assert.NotEmpty(r.Group);
            Assert.Contains(r.Setups, s => s.State == Availability.Available);
        });

        foreach (var (cardio, group, focus) in index.Rows.SelectMany(row =>
            row.Focus.Select(focus => (row.Cardio, row.Group, focus))).Distinct())
        {
            var selection = new CatalogSelection(cardio, group, focus);
            var expected = index.Rows.Where(r => r.Cardio == cardio && r.Group == group && r.Focus.Contains(focus)).ToArray();
            var items = await f.Service.SearchExercisesAsync(new(Gym, Scope: CatalogScope.Available, Limit: 100,
                Cardio: cardio, TargetGroup: group, Focus: focus), ct);
            Assert.Equal(expected.Select(r => r.ExerciseId).Order(), items.Select(x => x.Exercise.Id).Order());
            var equipment = index.EquipmentFor(selection);
            Assert.NotEmpty(equipment);
            foreach (var piece in equipment)
            {
                var query = selection with { EquipmentId = piece.Id };
                var filtered = await f.Service.SearchExercisesAsync(new(Gym, Scope: CatalogScope.Available,
                    Limit: 100, Cardio: cardio, TargetGroup: group, Focus: focus, EquipmentId: piece.Id), ct);
                Assert.Equal(index.Count(query), filtered.Length);
                Assert.NotEmpty(filtered);
                Assert.All(filtered, item => Assert.Contains(expected, row => row.ExerciseId == item.Exercise.Id &&
                    row.Setups.Any(s => piece.Id == Guid.Empty ? s.EquipmentIds.Length == 0 : s.EquipmentIds.Contains(piece.Id))));
            }
        }
    }

    [Fact]
    public async Task Barbell_preserves_all_three_press_angles_in_both_selection_orders()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        var index = await f.Service.GetCatalogFiltersAsync(Gym, "", false, ct);
        var bar = index.Equipment.Single(e => e.Name == "Veľká činka");
        var chest = new CatalogSelection(Group: "Hrudník");
        Assert.Contains(bar, index.EquipmentFor(chest));
        foreach (var (focus, ids) in new[] {
            ("Horná časť", new[] { "0047", "1257" }), ("Stred", new[] { "0025", "0122" }),
            ("Dolná časť", new[] { "0033", "0036" }) })
        {
            var angle = chest with { Focus = focus };
            Assert.Contains(bar, index.EquipmentFor(angle));
            var first = index.Reconcile(angle with { EquipmentId = bar.Id });
            var second = index.Reconcile(index.Reconcile(chest with { EquipmentId = bar.Id }) with { Focus = focus });
            Assert.Equal(first, second);
            Assert.Equal(bar.Id, first.EquipmentId);
            Assert.Equal(2, index.Count(first));
            var found = await f.Service.SearchExercisesAsync(new(Gym, Scope: CatalogScope.Available,
                TargetGroup: chest.Group, Focus: focus, EquipmentId: bar.Id), ct);
            Assert.Equal(ids, found.Select(x => x.Exercise.SourceId).Order());
        }
        var detail = await f.Service.GetExerciseAsync(Gym, (await f.Option("0033")).ExerciseId, ct);
        Assert.Equal(new[] { "Veľká činka", "Lavička so záporným sklonom", "Stojan" },
            Assert.Single(detail.Options).Components.Select(e => e.Name));
        await f.Service.SetExerciseFavoriteAsync(Gym, detail.Exercise.Id, true, ct);
        var favorites = await f.Service.GetCatalogFiltersAsync(Gym, "hlavou NADOL", true, ct);
        Assert.Equal(detail.Exercise.Id, Assert.Single(favorites.Rows).ExerciseId);
    }

    [Fact]
    public void Equipment_cannot_borrow_availability_from_an_unrelated_setup()
    {
        var id = Guid.NewGuid();
        var index = new CatalogFilterData([new(Guid.NewGuid(), false, "Ruky", ["Biceps"],
            [new(Availability.Available, []), new(Availability.Unverified, [id])])], [new(id, "Činka", null)]);
        Assert.Equal(Guid.Empty, Assert.Single(index.EquipmentFor(new())).Id);
        Assert.Equal(0, index.Count(new(EquipmentId: id)));
        Assert.Equal(1, index.Count(new(EquipmentId: id, AvailableOnly: false)));
        Assert.Equal(1, index.Count(new(EquipmentId: Guid.Empty)));
    }

    [Fact]
    public async Task Version_two_refreshes_only_built_in_guides_and_preserves_personal_notes()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        var option = await f.Option("0739");
        var custom = await f.Service.CreatePersonalExerciseAsync(Gym, "Vlastný", "Môj postup", "Nohy",
            MeasurementScheme.Bodyweight, ct);
        await f.Service.SaveExerciseNoteAsync(DemoSeed.Member, option.ExerciseId, option.OptionId, "Opierka 3.", ct);
        await f.Database.ExecuteAsync((db, tx) =>
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE metadata SET value='2' WHERE key='contentVersion';
                UPDATE exercises SET body=json_set(body,'$.steps',json_array('Starý postup'),'$.description','Starý postup')
                WHERE owner IS NULL;
                """;
            return cmd.ExecuteNonQuery();
        }, ct);
        f.Reopen();
        var current = await f.Service.GetExerciseAsync(Gym, option.ExerciseId, ct);
        Assert.Equal(5, current.Exercise.Steps.Length);
        Assert.Equal(current.Exercise.Description, string.Join(" ", current.Exercise.Steps));
        Assert.Equal(option.OptionId, Assert.Single(current.Options).Id);
        Assert.Equal("Opierka 3.", await f.Service.GetExerciseNoteAsync(DemoSeed.Member, option.ExerciseId, option.OptionId, ct));
        Assert.Equal("Môj postup", Assert.Single((await f.Service.GetExerciseAsync(Gym, custom.Id, ct)).Exercise.Steps));
    }

    [Fact]
    public async Task Version_one_upgrade_preserves_plans_favorites_and_gym_selection()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        var before = await f.Service.GetPlansAsync(DemoSeed.Member, ct);
        var old = (await f.Option("0289")).ExerciseId;
        var decline = await f.Option("0033");
        await f.Service.SetExerciseFavoriteAsync(Gym, old, true, ct);
        await f.Database.ExecuteAsync((db, tx) =>
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE metadata SET value='1' WHERE key='contentVersion';
                UPDATE exercises SET body=json_remove(body,'$.targetGroup','$.focus') WHERE owner IS NULL;
                DELETE FROM components WHERE option_id=$option;
                DELETE FROM options WHERE id=$option;
                DELETE FROM gym_selection WHERE exercise=$old;
                """;
            cmd.Parameters.AddWithValue("$option", decline.OptionId.ToString());
            cmd.Parameters.AddWithValue("$old", old.ToString());
            return cmd.ExecuteNonQuery();
        }, TestContext.Current.CancellationToken);
        f.Reopen();
        Assert.Equal(decline.OptionId, (await f.Option("0033")).OptionId);
        var fav = Assert.Single((await f.Service.GetCatalogFiltersAsync(Gym, "", true, ct)).Rows);
        Assert.Equal("Stred", Assert.Single(fav.Focus));
        Assert.DoesNotContain(await f.Service.SearchExercisesAsync(new(Gym), ct), x => x.Exercise.Id == old);
        Assert.Equal(before.Own.Select(x => x.Id), (await f.Service.GetPlansAsync(DemoSeed.Member, ct)).Own.Select(x => x.Id));
    }
}
