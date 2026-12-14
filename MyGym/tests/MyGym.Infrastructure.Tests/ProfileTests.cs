using MyGym.Core;

namespace MyGym.Infrastructure.Tests;

public sealed class ProfileTests
{
    [Fact]
    public async Task Rarity_uses_distinct_owners_instead_of_workout_count()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var ct = TestContext.Current.CancellationToken;
        await f.Database.ExecuteAsync((db, tx) =>
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO users(id,email,name,verified)
                VALUES('d31043d7-1005-4037-bc98-33040c63e132','desiaty@example.test','Test',1);
                INSERT INTO workouts(id,actor,owner,gym,day,start,version,body)
                SELECT u.id, u.id, u.id, w.gym, w.day, w.start, 1,
                    json_set(w.body, '$.ownerId', u.id, '$.actorId', u.id, '$.id', u.id)
                FROM users u CROSS JOIN (SELECT * FROM workouts LIMIT 1) w
                WHERE u.id NOT IN (SELECT owner FROM workouts) LIMIT 8
                """;
            return cmd.ExecuteNonQuery();
        }, ct);
        var p = await f.Service.GetProfileProgressAsync(ct);
        Assert.Equal(100m, p.Trophies.Single(t => t.Id == "start").CommunityPercent);
        Assert.Equal(10m, p.Trophies.Single(t => t.Id == "five").CommunityPercent);
        Assert.Equal(0m, p.Trophies.Single(t => t.Id == "platinum").CommunityPercent);
    }

    [Fact]
    public async Task Profile_is_personal_across_gyms_and_updates_after_history_correction()
    {
        await using var f = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<GymException>(() => f.Service.GetProfileProgressAsync(ct));
        var member = await f.Login();
        var p = await f.Service.GetProfileProgressAsync(ct);
        Assert.Equal(6, p.Sessions);
        Assert.Equal(6, p.Muscles.Single(m => m.Group == "Nohy").Exercises);
        Assert.All(p.Trophies, t => Assert.Null(t.CommunityPercent));
        var log = (await f.Service.GetHistoryAsync(new(member.Person.Id), ct))[0];
        var set = log.Sets.Single(s => s.Input.Kind == SetKind.Work);
        await f.Service.ReviseAsync(new(log.Id, set.Id, set.Input with { Values = new(100, 100000) }, "Oprava", log.Version), ct);
        var updated = await f.Service.GetProfileProgressAsync(ct);
        Assert.Equal(log.Id, updated.Trophies.Single(t => t.Id == "tons10").WorkoutId);
        Assert.Null(updated.Trophies.Single(t => t.Id == "bench100").EarnedOn);
        await f.Service.SignOutAsync(ct);
        await f.Login("peter");
        var other = await f.Service.GetProfileProgressAsync(ct);
        Assert.DoesNotContain(other.Trophies, t => t.WorkoutId == log.Id);
    }
}
