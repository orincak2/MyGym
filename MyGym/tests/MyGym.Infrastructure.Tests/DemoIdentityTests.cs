using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;

namespace MyGym.Infrastructure.Tests;

public sealed class DemoIdentityTests
{
    [Fact]
    public async Task T02_Registration_requires_verification_and_reset_changes_credentials()
    {
        await using var f = new DemoFixture();
        var action = await f.Service.RegisterAsync(new("new@example.test", "test-password", "Nový používateľ"));
        Assert.False((await f.Service.GetSessionAsync())!.Verified);
        await Assert.ThrowsAsync<GymException>(() => f.Service.SearchGymsAsync(""));
        await f.Service.VerifyEmailAsync(action.DemoCode!);
        Assert.True((await f.Service.GetSessionAsync())!.Verified);
        var gyms = await f.Service.SearchGymsAsync("");
        Assert.Equal(2, gyms.Length);
        var north = Assert.Single(gyms, gym => gym.Id == DemoSeed.North);
        Assert.Equal(AccessStatus.None, north.Access);
        Assert.Equal("#166975", north.PickerColors?.Dark.Accent);
        Assert.Equal("#14616A", north.PickerColors?.Light.Accent);
        Assert.Equal(ErrorCode.Forbidden,
            (await Assert.ThrowsAsync<GymException>(() => f.Service.GetThemeAsync(north.Id))).Code);
        var reset = await f.Service.RequestPasswordResetAsync("new@example.test");
        await f.Service.ResetPasswordAsync(reset.DemoCode!, "new-password");
        Assert.Null(await f.Service.GetSessionAsync());
        await Assert.ThrowsAsync<GymException>(() => f.Service.SignInAsync(new("new@example.test", "test-password")));
        Assert.True((await f.Service.SignInAsync(new("new@example.test", "new-password"))).Verified);
        await Assert.ThrowsAsync<GymException>(() => f.Service.ResetPasswordAsync(reset.DemoCode!, "other-password"));
    }

    [Theory]
    [InlineData(Provider.Apple)]
    [InlineData(Provider.Google)]
    [InlineData(Provider.Facebook)]
    public async Task T02_Provider_demo_identity_is_stable_and_separate_from_email(Provider provider)
    {
        await using var f = new DemoFixture();
        var member = await f.Login();
        var first = await f.Service.ProviderSignInAsync(provider, member.Person.Email);
        await f.Service.SignOutAsync();
        var second = await f.Service.ProviderSignInAsync(provider, null);
        Assert.Equal(first, second);
        Assert.NotEqual(member.Person.Id, first.Person.Id);
        Assert.True(first.Verified);
        Assert.Equal(provider, first.Provider);
    }

    [Theory]
    [InlineData("caka", AccessStatus.Pending)]
    [InlineData("zamietnuta", AccessStatus.Rejected)]
    public async Task T03_Restricted_active_gym_has_no_content_gate_bypass(string username, AccessStatus status)
    {
        await using var f = new DemoFixture();
        var session = await f.Login(username);
        Assert.Equal(DemoSeed.North, session.GymId);
        Assert.Equal(status, (await f.GetGym(DemoSeed.North)).Access);
        var rejected = await Assert.ThrowsAsync<GymException>(() => f.Service.SearchExercisesAsync(new(DemoSeed.North)));
        Assert.Equal(ErrorCode.Forbidden, rejected.Code);
        await Assert.ThrowsAsync<GymException>(() => f.Service.SwitchAsync(new(Guid.NewGuid(), DemoSeed.North, null)));
        await f.Service.SwitchAsync(new(Guid.NewGuid(), DemoSeed.Century, null));
        Assert.NotEmpty(await f.Service.SearchExercisesAsync(new(DemoSeed.Century)));
    }

    [Fact]
    public async Task Gym_opening_hours_use_the_local_day_of_each_gym()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var century = await f.GetGym(DemoSeed.Century);
        var north = await f.GetGym(DemoSeed.North);
        var beforeUtcMidnight = new DateTimeOffset(2026, 12, 4, 23, 30, 0, TimeSpan.Zero);
        var centuryDay = Rules.LocalDate(beforeUtcMidnight, century.TimeZoneId);
        var northDay = Rules.LocalDate(beforeUtcMidnight, north.TimeZoneId);

        Assert.Equal(DayOfWeek.Saturday, centuryDay.DayOfWeek);
        Assert.Equal(new GymOpeningInterval(6, 480, 1200), Assert.Single(Rules.OpeningHoursOn(century, centuryDay)!));
        Assert.Equal(new GymOpeningInterval(6, 360, 1320), Assert.Single(Rules.OpeningHoursOn(north, northDay)!));
    }

    [Fact]
    public async Task Gym_opening_hours_distinguish_unknown_closed_and_separate_intervals()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var gym = await f.GetGym(DemoSeed.Century);
        var monday = new DateOnly(2026, 12, 7);

        Assert.Null(Rules.OpeningHoursOn(gym with { WeeklyOpeningHours = null }, monday));
        Assert.Empty(Rules.OpeningHoursOn(gym with { WeeklyOpeningHours = [] }, monday)!);
        Assert.Null(Rules.OpeningHoursOn(gym with { WeeklyOpeningHours = [new(1, 1200, 480)] }, monday));
        var split = gym with { WeeklyOpeningHours = [new(1, 780, 1200), new(1, 540, 720), new(1, 480, 540)] };
        Assert.Equal(new[] { new GymOpeningInterval(1, 480, 720), new GymOpeningInterval(1, 780, 1200) },
            Rules.OpeningHoursOn(split, monday));
    }

    [Fact]
    public async Task T30_Delegate_can_only_manage_granted_operation_in_own_gym()
    {
        await using var f = new DemoFixture();
        await f.Login("peter");
        await Assert.ThrowsAsync<GymException>(() => f.Service.FindMembersAsync(DemoSeed.Century, ""));
        await Assert.ThrowsAsync<GymException>(() => f.Service.GetGrantsAsync(DemoSeed.Century));
        await f.Login("spravca");
        await f.Service.SetGrantAsync(DemoSeed.Century, DemoSeed.Trainer, Permission.Coach | Permission.ThemeManage);
        await f.Login("peter");
        var theme = await f.Service.GetThemeAsync(DemoSeed.Century);
        var updated = await f.Service.SaveThemeAsync(theme with { Radius = 22 });
        await Assert.ThrowsAsync<GymException>(() => f.Service.SaveThemeAsync(updated with { GymId = DemoSeed.North }));
        await f.Login("spravca");
        await f.Service.SetGrantAsync(DemoSeed.Century, DemoSeed.Trainer, Permission.Coach);
        await f.Login("peter");
        await Assert.ThrowsAsync<GymException>(() => f.Service.SaveThemeAsync(updated));
    }

    [Fact]
    public async Task Card_outline_persists_across_legacy_theme_updates_and_can_be_reset()
    {
        await using var f = new DemoFixture();
        await f.Login("spravca");
        var initial = await f.Service.GetThemeAsync(DemoSeed.Century);
        Assert.Null(initial.CardOutline);

        var outline = new CardOutlineSettings(true, "#137A48", "#D64951");
        var saved = await f.Service.SaveThemeAsync(initial with { CardOutline = outline });
        Assert.Equal(outline, (await f.Service.GetThemeAsync(DemoSeed.Century)).CardOutline);
        saved = await f.Service.SaveThemeAsync(saved with { CardOutline = null, Logo = "Test" });
        Assert.Equal(outline, saved.CardOutline);

        var disabled = outline with { Enabled = false };
        saved = await f.Service.SaveThemeAsync(saved with { CardOutline = disabled });
        Assert.Equal(disabled, (await f.Service.GetThemeAsync(DemoSeed.Century)).CardOutline);
        await f.Service.SaveThemeAsync(saved with { CardOutline = new() });
        Assert.Equal(new CardOutlineSettings(), (await f.Service.GetThemeAsync(DemoSeed.Century)).CardOutline);

        await f.Login();
        Assert.Null((await f.Service.GetThemeAsync(DemoSeed.North)).CardOutline);
    }

    [Fact]
    public async Task Button_appearance_validates_and_persists_per_gym_across_legacy_updates()
    {
        await using var f = new DemoFixture();
        await f.Login("spravca");
        var initial = await f.Service.GetThemeAsync(DemoSeed.Century);
        Assert.Null(initial.Buttons);

        var buttons = new ButtonAppearanceSettings(new("#EDF9F3", "#142F24"), new("#137A48", "#FFFFFF"));
        var custom = initial with { ButtonRadius = 24, Buttons = buttons };
        await Assert.ThrowsAsync<GymException>(() => f.Service.SaveThemeAsync(custom with
        {
            Buttons = buttons with { Dark = new("#137A48", "#137A48") }
        }));

        var saved = await f.Service.SaveThemeAsync(custom);
        var reloaded = await f.Service.GetThemeAsync(DemoSeed.Century);
        Assert.Equal(buttons, reloaded.Buttons);
        Assert.Equal(24, ThemeRules.ButtonCornerRadius(reloaded));
        var legacy = await f.Service.SaveThemeAsync(saved with { Buttons = null, ButtonRadius = null, Logo = "Test" });
        Assert.Equal(buttons, legacy.Buttons);
        Assert.Equal(24, ThemeRules.ButtonCornerRadius(legacy));
        var reset = await f.Service.SaveThemeAsync(legacy with { Buttons = new() });
        Assert.Equal(new ButtonAppearanceSettings(), reset.Buttons);

        await f.Login();
        Assert.Null((await f.Service.GetThemeAsync(DemoSeed.North)).Buttons);
    }

    [Fact]
    public async Task T33_Signout_and_account_switch_preserve_only_owners_local_draft()
    {
        await using var f = new DemoFixture();
        await f.Login();
        var draft = await f.Draft();
        await f.Service.SignOutAsync();
        await Assert.ThrowsAsync<GymException>(() => f.Drafts.GetAsync(DemoSeed.Member));
        await f.Login("peter");
        Assert.Null(await f.Drafts.GetAsync(DemoSeed.Member));
        await f.Login();
        Assert.Equal(draft.Id, (await f.Drafts.GetAsync(DemoSeed.Member))!.Id);
    }
}
