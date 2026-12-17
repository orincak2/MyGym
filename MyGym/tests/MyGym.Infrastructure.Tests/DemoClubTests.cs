using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Infrastructure.Tests;

public sealed class DemoClubTests
{
    [Fact]
    public async Task Catalog_filters_intersect_before_paging_and_reverse_sort_is_stable()
    {
        await using var f = new DemoFixture(); await f.Login();
        var cardio = await f.Service.SearchExercisesAsync(new(DemoSeed.Century, Scope: CatalogScope.All, Cardio: true, Limit: 100));
        Assert.NotEmpty(cardio); Assert.All(cardio, x => Assert.Equal(MeasurementScheme.Cardio, x.Exercise.Scheme));
        var ascending = await f.Service.SearchExercisesAsync(new(DemoSeed.Century, Scope: CatalogScope.Gym, Limit: 100));
        var descending = await f.Service.SearchExercisesAsync(new(DemoSeed.Century, Scope: CatalogScope.Gym, Limit: 100, Descending: true));
        Assert.Equal(ascending.Reverse().Select(x => x.Exercise.Id), descending.Select(x => x.Exercise.Id));
        var piece = (await f.Service.GetEquipmentAsync(DemoSeed.Century)).First();
        var equipment = await f.Service.SearchExercisesAsync(new(DemoSeed.Century, Scope: CatalogScope.All, EquipmentId: piece.Id, Limit: 100));
        foreach (var item in equipment)
            Assert.Contains((await f.Service.GetExerciseAsync(DemoSeed.Century, item.Exercise.Id)).Options, o => o.Components.Any(c => c.Id == piece.Id));
        Assert.Empty(await f.Service.SearchExercisesAsync(new(DemoSeed.Century, Scope: CatalogScope.All, OwnOnly: true)));
    }

    [Fact]
    public async Task T09_Qr_does_not_decrement_until_accepted_event_and_replay_is_idempotent()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var membership = (await f.Service.GetMembershipsAsync(DemoSeed.Century)).Single(m => m.Remaining == 10);
        var pass = await f.Service.IssueEntryPassAsync(DemoSeed.Century, membership.Id);
        Assert.StartsWith("mygym-demo:v1:", pass.Payload);
        Assert.Equal(10, await Balance());
        var eventId = Guid.NewGuid();
        var first = await f.Service.ConfirmEntryAsync(pass.Id, eventId);
        var second = await f.Service.ConfirmEntryAsync(pass.Id, eventId);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(9, await Balance());
        await Assert.ThrowsAsync<GymException>(() => f.Service.ConfirmEntryAsync(pass.Id, Guid.NewGuid()));
        Assert.Equal(9, await Balance());
        var expired = (await f.Service.GetMembershipsAsync(DemoSeed.Century)).Single(m => m.ValidUntil < f.Clock.GetUtcNow());
        await Assert.ThrowsAsync<GymException>(() => f.Service.IssueEntryPassAsync(DemoSeed.Century, expired.Id));

        async Task<int?> Balance() => (await f.Service.GetMembershipsAsync(DemoSeed.Century)).Single(m => m.Id == membership.Id).Remaining;
    }

    [Fact]
    public async Task T10_Day_boundary_closes_visit_without_fabricated_duration_and_workout_remains()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft();
        var entitlement = (await f.Service.GetMembershipsAsync(DemoSeed.Century)).First(m => m.Remaining == 10);
        var pass = await f.Service.IssueEntryPassAsync(DemoSeed.Century, entitlement.Id);
        var visit = await f.Service.ConfirmEntryAsync(pass.Id, Guid.NewGuid());
        f.Clock.Advance(TimeSpan.FromDays(1));
        var closed = (await f.Service.GetVisitsAsync(DemoSeed.Century)).Single(v => v.Id == visit.Id);
        Assert.Equal(ExitSource.DayBoundaryUnknownExit, closed.Source);
        Assert.NotNull(closed.ClosedAt);
        Assert.Null(closed.ExitedAt);
        Assert.Equal(draft.Id, (await f.Drafts.GetAsync(DemoSeed.Member))!.Id);
        var system = await f.Service.ConfirmExitAsync(visit.Id, Guid.NewGuid(), visit.EnteredAt.AddMinutes(40));
        Assert.Equal(ExitSource.System, system.Source);
        await f.Login("recepcia");
        await f.Service.CorrectVisitAsync(new(visit.Id, visit.EnteredAt.AddMinutes(45), "Oprava z demo čítačky", system.Version));
        var corrected = (await f.Service.GetGymVisitsAsync(DemoSeed.Century)).Single(v => v.Id == visit.Id);
        Assert.Equal(ExitSource.Correction, corrected.Source);
        Assert.Equal(45, (corrected.ExitedAt - corrected.EnteredAt)!.Value.TotalMinutes);
    }

    [Fact]
    public async Task T11_T12_Full_group_request_holds_no_seat_and_full_service_is_rejected()
    {
        await using var f = new DemoFixture();
        await f.Login("alex"); // No linked membership.
        var spin = await f.Service.GetSlotAsync(DemoSeed.StableId("slot-spinning"));
        var sauna = await f.Service.GetSlotAsync(DemoSeed.StableId("slot-sauna"));
        var invalid = await Assert.ThrowsAsync<GymException>(() =>
            f.Service.BookAsync(new(Guid.NewGuid(), sauna.Id, sauna.Version, RequestKind.OverCapacity)));
        Assert.Equal(ErrorCode.CapacityChanged, invalid.Code);

        var request = new BookingRequest(Guid.NewGuid(), spin.Id, spin.Version, RequestKind.OverCapacity);
        var booking = await f.Service.BookAsync(request);
        Assert.Equal(BookingStatus.PendingApproval, booking.Status);
        Assert.False(booking.HoldsSeat);
        Assert.Equal(booking.Id, (await f.Service.BookAsync(request)).Id);
        await f.Login("recepcia");
        await Assert.ThrowsAsync<GymException>(() => f.Service.DecideBookingAsync(booking.Id, booking.Version, true));
        await f.Login("peter");
        await f.Service.DecideBookingAsync(booking.Id, booking.Version, true);
        var after = await f.Service.GetSlotAsync(spin.Id);
        Assert.Equal((2, 2), (after.Capacity, after.Held));
    }

    [Fact]
    public async Task T11_Concurrent_requests_and_duplicate_submissions_do_not_overbook_capacity()
    {
        await using var f = new DemoFixture();
        await f.Login("spravca");
        var now = f.Clock.GetUtcNow();
        var slot = await f.Service.SaveSlotAsync(new(null, DemoSeed.Century, "Kruhový tréning", SlotKind.Service,
            now.AddHours(2), now.AddHours(3), now.AddHours(1), null, 1, 2, 0, false));
        await f.Login("alex");
        var request = new BookingRequest(Guid.NewGuid(), slot.Id, slot.Version, RequestKind.Normal);
        var repeated = await Task.WhenAll(f.Service.BookAsync(request), f.Service.BookAsync(request));
        Assert.Equal(repeated[0].Id, repeated[1].Id);
        await f.Login("lucia");
        var result = await Assert.ThrowsAsync<GymException>(() =>
            f.Service.BookAsync(new(Guid.NewGuid(), slot.Id, slot.Version, RequestKind.Normal)));
        Assert.Equal(ErrorCode.CapacityChanged, result.Code);
        Assert.Equal(1, (await f.Service.GetSlotAsync(slot.Id)).Held);
    }

    [Fact]
    public async Task T13_Normal_pending_holds_the_seat_and_expires_at_start()
    {
        await using var f = new DemoFixture();
        await f.Login("spravca");
        var now = f.Clock.GetUtcNow();
        var next = await f.Service.SaveSlotAsync(new(null, DemoSeed.Century, "Cyklistika", SlotKind.Group,
            now.AddHours(3), now.AddHours(4), now.AddHours(2), DemoSeed.Trainer, 2, 1, 0, false));
        await f.Login("peter");
        var prior = Assert.Single(await f.Service.GetSlotBookingsAsync(DemoSeed.StableId("slot-past")));
        Assert.Equal(Attendance.Unknown, prior.Attendance);
        await f.Service.MarkAttendanceAsync(prior.Id, prior.Version, Attendance.NoShow);
        await f.Login();
        var pending = await f.Service.BookAsync(new(Guid.NewGuid(), next.Id, next.Version, RequestKind.Normal));
        Assert.Equal(ApprovalReason.PenaltyThreshold, pending.Reasons);
        Assert.Equal(BookingStatus.PendingApproval, pending.Status);
        Assert.True(pending.HoldsSeat);
        f.Clock.Advance(TimeSpan.FromHours(3));
        var expired = (await f.Service.GetBookingsAsync()).Single(b => b.Id == pending.Id);
        Assert.Equal(BookingStatus.Expired, expired.Status);
        Assert.False(expired.HoldsSeat);
    }

    [Fact]
    public async Task T14_T31_Provider_edits_keep_reservations_and_emit_inbox_independent_of_delivery()
    {
        await using var f = new DemoFixture();
        await f.Login("peter");
        var old = await f.Service.GetSlotAsync(DemoSeed.StableId("slot-yoga"));
        f.Faults.Set(DemoFault.DeliveryFailure);
        var updated = await f.Service.SaveSlotAsync(new(old.Id, old.GymId, old.Name, old.Kind, old.Start.AddHours(1),
            old.End.AddHours(1), old.Deadline.AddHours(1), old.TrainerId, 1, old.PenaltyThreshold, old.Version, false));
        Assert.Equal(1, updated.Held);
        await Assert.ThrowsAsync<GymException>(() => f.Service.SaveSlotAsync(new(old.Id, old.GymId, old.Name, old.Kind,
            old.Start, old.End, old.Deadline, old.TrainerId, 1, old.PenaltyThreshold, old.Version, false)));
        await f.Login();
        var update = Assert.Single(await f.Service.GetInboxAsync());
        Assert.Equal(old.Id, update.TargetId);
        Assert.False(update.Read);
        await f.Service.MarkReadAsync(update.Id);
        Assert.True(Assert.Single(await f.Service.GetInboxAsync()).Read);
        Assert.Contains(await f.Service.GetBookingsAsync(), b => b.Slot.Id == old.Id && b.Status == BookingStatus.Confirmed);
    }

    [Fact]
    public async Task T15_T16_T17_Catalog_uses_complete_combinations_curated_count_and_private_favorites()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var all = new List<CatalogItem>();
        for (var offset = 0; offset < 300; offset += 100)
            all.AddRange(await f.Service.SearchExercisesAsync(new(DemoSeed.Century, Scope: CatalogScope.All, Offset: offset, Limit: 100)));
        Assert.Equal(255, all.Count);
        Assert.Equal(50, all.Count(x => x.Exercise.Curated));
        Assert.All(all, item =>
        {
            Assert.NotEmpty(item.Exercise.Name);
            Assert.NotEmpty(item.Exercise.Original);
            Assert.InRange(item.Exercise.Steps.Length, 4, 5);
            Assert.Equal(item.Exercise.Description, string.Join(" ", item.Exercise.Steps));
            Assert.All(item.Exercise.Steps, step => Assert.False(string.IsNullOrWhiteSpace(step)));
        });
        var exercise = all.Single(x => x.Exercise.SourceId == "0289").Exercise;
        var before = await f.Service.GetExerciseAsync(DemoSeed.Century, exercise.Id);
        Assert.Equal(2, Assert.Single(before.Options).Components.Length);
        await f.Service.SetExerciseFavoriteAsync(DemoSeed.Century, exercise.Id, true);
        Assert.True((await f.Service.GetExerciseAsync(DemoSeed.Century, exercise.Id)).Favorite);
        await f.Login("spravca");
        Assert.False((await f.Service.GetExerciseAsync(DemoSeed.Century, exercise.Id)).Favorite);
        var component = before.Options[0].Components.Single(p => p.Unit == LoadUnit.None);
        await f.Service.SaveEquipmentAsync(new(component.Id, component.GymId, component.Name, component.Kind,
            component.Unit, component.Settings, true, component.Version));
        var after = await f.Service.GetExerciseAsync(DemoSeed.Century, exercise.Id);
        Assert.Equal(Availability.Missing, Assert.Single(after.Options).Availability);
        Assert.DoesNotContain(await f.Service.SearchExercisesAsync(new(DemoSeed.Century, Scope: CatalogScope.Available, Limit: 100)),
            item => item.Exercise.Id == exercise.Id);
        var alternatives = await f.Service.GetAlternativesAsync(DemoSeed.Century, exercise.Id, before.Options[0].Id);
        Assert.InRange(alternatives.Length, 0, 2);
        Assert.All(alternatives, option => Assert.Equal(Availability.Available, option.Availability));
    }

    [Fact]
    public async Task T01_T36_Seed_reopen_preserves_draft_and_schema_mismatch_preserves_database()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft();
        var first = await f.Service.GetPlansAsync(DemoSeed.Member);
        await f.Database.ExecuteAsync((db, tx) =>
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                DROP INDEX draft_actor_revision;
                DROP INDEX equipment_gym_archive;
                DROP INDEX booking_slot_seat;
                DELETE FROM schema_migrations WHERE id='002_lookup_indexes';
                UPDATE metadata SET value='0' WHERE key='contentVersion';
                """;
            return cmd.ExecuteNonQuery();
        }, TestContext.Current.CancellationToken);
        f.Reopen();
        Assert.Equal(draft.Id, (await f.Drafts.GetAsync(DemoSeed.Member))!.Id);
        Assert.Equal(first.Own.Select(p => p.Id), (await f.Service.GetPlansAsync(DemoSeed.Member)).Own.Select(p => p.Id));
        await f.Database.ExecuteAsync((db, tx) =>
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE schema_migrations SET checksum='bad'";
            return cmd.ExecuteNonQuery();
        }, TestContext.Current.CancellationToken);
        var original = new FileInfo(f.PathToDatabase).Length;
        f.Reopen();
        Assert.Equal(ErrorCode.StorageFailure,
            (await Assert.ThrowsAsync<GymException>(() => f.Database.InitializeAsync())).Code);
        Assert.True(File.Exists(f.PathToDatabase));
        Assert.Equal(original, new FileInfo(f.PathToDatabase).Length);
    }
}
