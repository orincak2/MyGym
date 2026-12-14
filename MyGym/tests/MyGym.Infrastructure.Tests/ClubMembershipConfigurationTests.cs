using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Server;

namespace MyGym.Infrastructure.Tests;

public sealed class ClubMembershipConfigurationTests
{
    [Fact]
    public async Task Club_can_configure_its_own_product_names_and_access_zones_without_affecting_other_clubs()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = new ServerAccounts(fixture.Database, fixture.Clock, fixture.Faults);
        var member = await Service("martin");
        var staff = await Service("recepcia");
        var north = DemoSeed.North;
        var sample = DemoSeed.Century;
        var namedArea = new GymEntryArea(EntryArea.Hyrox, "Pilates štúdio");
        Assert.Equal(ErrorCode.Forbidden, (await Assert.ThrowsAsync<GymException>(() => staff.SaveEntryAreasAsync(north, [namedArea], ct))).Code);
        Assert.Equal(ErrorCode.Forbidden, (await Assert.ThrowsAsync<GymException>(() => member.SaveEntryAreasAsync(sample, [namedArea], ct))).Code);

        await fixture.Database.ExecuteAsync((db, tx) =>
        {
            using var command = db.CreateCommand();
            command.Transaction = tx;
            command.CommandText = "INSERT INTO grants(gym,user_id,permissions) VALUES($gym,$person,$flags)";
            command.Parameters.AddWithValue("$gym", north.ToString("D"));
            command.Parameters.AddWithValue("$person", DemoSeed.Reception.ToString("D"));
            command.Parameters.AddWithValue("$flags", (int)Permission.MembershipManage);
            return command.ExecuteNonQuery();
        }, ct);

        await staff.SaveEntryAreasAsync(north, [namedArea], ct);
        Assert.Contains(await member.GetEntryAreasAsync(north, ct), item => item == namedArea);
        Assert.Contains(await member.GetEntryAreasAsync(sample, ct), item => item.Area == namedArea.Area && item.Name == "HYROX");

        var product = new MembershipProduct(Guid.NewGuid(), north, "pilates-8", "Pilates – 8 tréningov", EntitlementKind.Count,
            namedArea.Area, 3350, 30, MembershipTermUnit.Days, 8, false, true);
        Assert.Equal(product, await staff.SaveMembershipProductAsync(north, product, ct));
        Assert.Equal(product, Assert.Single(await member.GetMembershipProductsAsync(north, ct)));
        Assert.DoesNotContain(await member.GetMembershipProductsAsync(sample, ct), item => item.Code == product.Code);
        Assert.Equal(ErrorCode.Conflict, (await Assert.ThrowsAsync<GymException>(() => staff.SaveMembershipProductAsync(sample,
            product with { GymId = sample }, ct))).Code);

        var today = Rules.LocalDate(fixture.Clock.GetUtcNow(), "Europe/Bratislava");
        var issued = await staff.IssueMembershipAsync(north, new(Guid.NewGuid(), product.Id, "martin@example.test", today), ct);
        Assert.Equal(product.Name, issued.Name);
        Assert.Equal(8, issued.Remaining);
        await staff.SaveMembershipProductAsync(north, product with { Name = "Pilates Plus", Entries = 12 }, ct);
        Assert.Contains(await member.GetMembershipsAsync(north, ct), item => item.Id == issued.Id && item.Name == product.Name && item.Remaining == 8);

        async Task<DemoService> Service(string account) => accounts.ForAccess(
            (await accounts.SignInAsync(new(account + "@example.test", DemoSeed.Password), ct)).Tokens.AccessToken);
    }

    [Fact]
    public async Task Partner_activation_is_per_club_and_only_the_admin_can_read_or_edit_its_settings()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = new ServerAccounts(fixture.Database, fixture.Clock, fixture.Faults);
        var admin = await Service("spravca");
        var member = await Service("martin");
        var gym = DemoSeed.Century;
        const EntryPartner partner = EntryPartner.UpBalansea;
        await Assert.ThrowsAsync<GymException>(() => member.GetEntryPartnerSettingsAsync(gym, partner, ct));
        Assert.Equal(2, (await member.GetEntryPartnersAsync(gym, ct)).Length);
        Assert.Empty(await member.GetEntryPartnersAsync(DemoSeed.North, ct));

        var settings = new EntryPartnerSettings("fixture-venue", EntryArea.CrossFit, PartnerProofFormat.OfficialApp, false);
        await admin.SaveEntryPartnerAsync(gym, partner, settings, ct);
        Assert.Equal(settings, await admin.GetEntryPartnerSettingsAsync(gym, partner, ct));
        Assert.DoesNotContain(await member.GetEntryPartnersAsync(gym, ct), item => item.Partner == partner);

        async Task<DemoService> Service(string account) => accounts.ForAccess(
            (await accounts.SignInAsync(new(account + "@example.test", DemoSeed.Password), ct)).Tokens.AccessToken);
    }
}
