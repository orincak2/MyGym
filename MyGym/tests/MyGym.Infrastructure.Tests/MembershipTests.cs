using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Server;

namespace MyGym.Infrastructure.Tests;

public sealed class MembershipTests
{
    [Fact]
    public async Task Catalog_grants_use_the_local_calendar_and_keep_the_terms_of_issued_memberships()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = new ServerAccounts(fixture.Database, fixture.Clock, fixture.Faults);
        var staff = await SignInAsync(accounts, "recepcia", ct);
        var member = await SignInAsync(accounts, "martin", ct);
        var products = await member.GetMembershipProductsAsync(DemoSeed.Century, ct);
        Assert.Equal(9, products.Length);
        var product = products.Single(value => value.Code == "prime-month-discount");
        Assert.Equal(4200, product.PriceCents);
        Assert.Equal(EntryArea.Fitness | EntryArea.Hyrox | EntryArea.CrossFit | EntryArea.FightZone, product.Areas);
        Assert.Empty(await member.GetMembershipProductsAsync(DemoSeed.North, ct));

        var request = new MembershipIssue(Guid.NewGuid(), product.Id, "martin@example.test", new DateOnly(2028, 1, 31));
        Assert.Equal(ErrorCode.Forbidden, (await Assert.ThrowsAsync<GymException>(() => member.IssueMembershipAsync(DemoSeed.Century, request, ct))).Code);
        Assert.Equal("DiscountProofRequired", (await Assert.ThrowsAsync<GymException>(() => staff.IssueMembershipAsync(DemoSeed.Century, request, ct))).MessageKey);
        var accepted = request with { DiscountEligibilityConfirmed = true };
        var issued = await staff.IssueMembershipAsync(DemoSeed.Century, accepted, ct);
        Assert.Equal(new DateOnly(2028, 2, 29), Rules.LocalDate(issued.ValidUntil, "Europe/Bratislava"));
        Assert.Equal(MembershipStatus.Scheduled, issued.StatusAt(issued.ValidFrom.AddTicks(-1)));
        Assert.Equal(MembershipStatus.Active, issued.StatusAt(issued.ValidFrom));
        Assert.Equal(MembershipStatus.Expired, issued.StatusAt(issued.ValidUntil));
        Assert.Null(issued.Remaining);

        await staff.SaveMembershipProductAsync(DemoSeed.Century, product with { PriceCents = 4500, Areas = EntryArea.Fitness, Enabled = false }, ct);
        Assert.DoesNotContain(await member.GetMembershipProductsAsync(DemoSeed.Century, ct), item => item.Id == product.Id);
        var replay = await staff.IssueMembershipAsync(DemoSeed.Century, accepted, ct);
        Assert.Equal(issued, replay);
        Assert.Equal(4200, replay.PriceCents);
        var altered = await Assert.ThrowsAsync<GymException>(() => staff.IssueMembershipAsync(DemoSeed.Century,
            accepted with { StartsOn = request.StartsOn.AddDays(1) }, ct));
        Assert.Equal("OperationConflict", altered.MessageKey);
        await staff.RevokeMembershipAsync(DemoSeed.Century, issued.Id, "Oprava skúšobného priradenia", ct);
        var revoked = (await member.GetMembershipsAsync(DemoSeed.Century, ct)).Single(item => item.Id == issued.Id);
        Assert.Equal(MembershipStatus.Disabled, revoked.StatusAt(issued.ValidFrom));
    }

    [Fact]
    public async Task Accepted_area_consumes_a_single_entry_at_most_once_and_exit_does_not_consume_balance()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = new ServerAccounts(fixture.Database, fixture.Clock, fixture.Faults);
        var staff = await SignInAsync(accounts, "recepcia", ct);
        var member = await SignInAsync(accounts, "martin", ct);
        var gym = DemoSeed.Century;
        var product = (await staff.GetMembershipProductsAsync(gym, ct)).Single(item => item.Code == "hybrid-entry");
        var start = Rules.LocalDate(fixture.Clock.GetUtcNow(), "Europe/Bratislava");
        var entitlement = await staff.IssueMembershipAsync(gym, new(Guid.NewGuid(), product.Id, "martin@example.test", start), ct);
        var first = await member.IssueEntryPassAsync(gym, entitlement.Id, ct);
        var second = await member.IssueEntryPassAsync(gym, entitlement.Id, ct);
        var receipt = new EntryConfirmation(Guid.NewGuid(), EntryArea.CrossFit);
        Assert.Equal("EntryAreaNotCovered", (await Assert.ThrowsAsync<GymException>(() => staff.ConfirmMembershipEntryAsync(gym, first.Id,
            receipt with { Area = EntryArea.Fitness }, ct))).MessageKey);
        Assert.Equal(1, (await member.GetMembershipsAsync(gym, ct)).Single(item => item.Id == entitlement.Id).Remaining);

        var visits = await Task.WhenAll(TryScanAsync(first.Id, receipt), TryScanAsync(second.Id, receipt with { OperationId = Guid.NewGuid() }));
        var accepted = Assert.Single(visits.OfType<Visit>());
        var usedPass = accepted.Id == visits[0]?.Id ? first : second;
        Assert.Equal(EntryArea.CrossFit, accepted.Area);
        Assert.Equal(entitlement.Id, accepted.EntitlementId);
        var exitPass = await member.IssueExitPassAsync(accepted.Id, ct);
        var exitOperation = Guid.NewGuid();
        var closed = await staff.ConfirmReaderExitAsync(gym, exitPass.Id, exitOperation, ct);
        Assert.Equal(ExitSource.System, closed.Source);
        Assert.Equal(closed, await staff.ConfirmReaderExitAsync(gym, exitPass.Id, exitOperation, ct));
        Assert.Equal("PassUsed", (await Assert.ThrowsAsync<GymException>(() => staff.ConfirmMembershipEntryAsync(gym, usedPass.Id,
            receipt with { OperationId = Guid.NewGuid() }, ct))).MessageKey);
        Assert.Equal(0, (await member.GetMembershipsAsync(gym, ct)).Single(item => item.Id == entitlement.Id).Remaining);

        async Task<Visit?> TryScanAsync(Guid pass, EntryConfirmation operation)
        {
            try { return await staff.ConfirmMembershipEntryAsync(gym, pass, operation, ct); }
            catch (GymException error) when (error.MessageKey is "EntitlementInvalid" or "ActiveVisit") { return null; }
        }
    }

    [Fact]
    public async Task Partner_acceptance_requires_staff_validates_the_offer_and_honors_daily_and_receipt_limits()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = new ServerAccounts(fixture.Database, fixture.Clock, fixture.Faults);
        var gym = DemoSeed.Century;
        var staff = await SignInAsync(accounts, "recepcia", ct);
        var member = await SignInAsync(accounts, "martin", ct);
        var admin = await SignInAsync(accounts, "spravca", ct);
        var request = new PartnerEntryConfirmation(Guid.NewGuid(), "martin@example.test", EntryPartner.MultiSport,
            EntryArea.Fitness, PartnerProofFormat.PhysicalCard, "fixture-receipt-1");

        Assert.Equal(2, (await member.GetEntryPartnersAsync(gym, ct)).Length);
        Assert.Equal(ErrorCode.Forbidden, (await Assert.ThrowsAsync<GymException>(() => member.ConfirmPartnerEntryAsync(gym, request, ct))).Code);
        Assert.Equal("EntryAreaNotCovered", (await Assert.ThrowsAsync<GymException>(() => staff.ConfirmPartnerEntryAsync(gym,
            request with { Area = EntryArea.RecoveryRoom }, ct))).MessageKey);
        Assert.Equal("PartnerProofNotAccepted", (await Assert.ThrowsAsync<GymException>(() => staff.ConfirmPartnerEntryAsync(gym,
            request with { Partner = EntryPartner.UpBalansea }, ct))).MessageKey);

        var accepted = await staff.ConfirmPartnerEntryAsync(gym, request, ct);
        Assert.Equal(EntryPartner.MultiSport, accepted.Partner);
        Assert.Null(accepted.EntitlementId);
        Assert.Equal(accepted, await staff.ConfirmPartnerEntryAsync(gym, request, ct));
        Assert.Equal("PartnerReceiptUsed", (await Assert.ThrowsAsync<GymException>(() => staff.ConfirmPartnerEntryAsync(gym,
            request with { OperationId = Guid.NewGuid(), Email = "alex@example.test" }, ct))).MessageKey);
        await member.EndVisitAsync(accepted.Id, ct);
        var another = request with { OperationId = Guid.NewGuid(), ReceiptReference = "fixture-receipt-2" };
        Assert.Equal("PartnerDailyEntryUsed", (await Assert.ThrowsAsync<GymException>(() => staff.ConfirmPartnerEntryAsync(gym, another, ct))).MessageKey);
        var now = fixture.Clock.GetUtcNow();
        var tomorrow = Rules.LocalDate(now, "Europe/Bratislava").AddDays(1);
        var midnight = MembershipRules.Validity(tomorrow, 1, MembershipTermUnit.Days, "Europe/Bratislava").From;
        fixture.Clock.Advance(midnight - now + TimeSpan.FromMinutes(1));
        staff = await SignInAsync(accounts, "recepcia", ct);
        member = await SignInAsync(accounts, "martin", ct);
        admin = await SignInAsync(accounts, "spravca", ct);
        await Assert.ThrowsAsync<GymException>(() => staff.ConfirmPartnerEntryAsync(gym,
            another with { OperationId = Guid.NewGuid(), ReceiptReference = request.ReceiptReference }, ct));
        var next = await staff.ConfirmPartnerEntryAsync(gym, another, ct);
        await member.EndVisitAsync(next.Id, ct);

        var offer = new EntryPartnerSettings("fixture-up-venue", EntryArea.Fitness, PartnerProofFormat.OfficialApp, false);
        Assert.Equal(ErrorCode.Forbidden, (await Assert.ThrowsAsync<GymException>(() => staff.SaveEntryPartnerAsync(gym, EntryPartner.UpBalansea, offer, ct))).Code);
        await admin.SaveEntryPartnerAsync(gym, EntryPartner.UpBalansea, offer, ct);
        Assert.Single(await member.GetEntryPartnersAsync(gym, ct));
        Assert.Equal(ErrorCode.NotConfigured, (await Assert.ThrowsAsync<GymException>(() => staff.ConfirmPartnerEntryAsync(gym,
            another with { OperationId = Guid.NewGuid(), Partner = EntryPartner.UpBalansea, Format = PartnerProofFormat.OfficialApp }, ct))).Code);
        Assert.Contains(await member.GetMembershipsAsync(gym, ct), item => item.Remaining == 10);
    }

    [Fact]
    public void Sixty_days_and_calendar_months_follow_gym_dates_across_dst_and_leap_years()
    {
        const string zone = "Europe/Bratislava";
        var day = new DateOnly(2026, 3, 1);
        var range = MembershipRules.Validity(day, 60, MembershipTermUnit.Days, zone);
        Assert.Equal(day, Rules.LocalDate(range.From, zone));
        Assert.Equal(new DateOnly(2026, 4, 30), Rules.LocalDate(range.Until, zone));
        Assert.Equal(TimeSpan.FromHours(59 * 24 + 23), range.Until - range.From);
        var year = MembershipRules.Validity(new DateOnly(2028, 2, 29), 12, MembershipTermUnit.Months, zone);
        Assert.Equal(new DateOnly(2029, 2, 28), Rules.LocalDate(year.Until, zone));
        Assert.False(MembershipRules.Covers(EntryArea.All, EntryArea.Fitness | EntryArea.Hyrox));
    }

    private static async Task<DemoService> SignInAsync(ServerAccounts accounts, string account, CancellationToken ct)
    {
        var signedIn = await accounts.SignInAsync(new(account + "@example.test", DemoSeed.Password), ct);
        return accounts.ForAccess(signedIn.Tokens.AccessToken);
    }
}
