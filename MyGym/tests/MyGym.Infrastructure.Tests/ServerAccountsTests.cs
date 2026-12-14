using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Server;

namespace MyGym.Infrastructure.Tests;

public sealed class ServerAccountsTests
{
    [Fact]
    public async Task Server_sessions_are_isolated_and_unverified_accounts_cannot_load_gym_data()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = new ServerAccounts(fixture.Database, fixture.Clock, fixture.Faults);
        var credentials = new Credentials("new@example.test", "test-password", "Nový používateľ");
        var registered = await accounts.RegisterAsync(credentials, ct);
        var first = accounts.ForAccess(registered.Tokens.AccessToken);
        Assert.False(registered.Session.Verified);
        Assert.Equal(ErrorCode.Forbidden, (await Assert.ThrowsAsync<GymException>(() => first.SearchGymsAsync("", ct))).Code);

        var other = await accounts.SignInAsync(new("martin@example.test", DemoSeed.Password), ct);
        var second = accounts.ForAccess(other.Tokens.AccessToken);
        var code = (await first.RequestVerificationAsync(ct)).DemoCode!;
        await Assert.ThrowsAsync<GymException>(() => second.VerifyEmailAsync(code, ct));
        await first.VerifyEmailAsync(code, ct);
        await Assert.ThrowsAsync<GymException>(() => first.VerifyEmailAsync(code, ct));
        await first.RequestAccessAsync(DemoSeed.Century, ct);
        await first.SwitchAsync(new(Guid.NewGuid(), DemoSeed.Century, null), ct);

        await fixture.Login("peter");
        Assert.Equal(credentials.Email, (await first.GetSessionAsync(ct))!.Person.Email);
        Assert.Equal(DemoSeed.Member, (await second.GetSessionAsync(ct))!.Person.Id);
        await accounts.SignOutAsync(other.Tokens.AccessToken, ct);
        Assert.Null(await second.GetSessionAsync(ct));
        Assert.True((await first.GetSessionAsync(ct))!.Verified);
    }

    [Fact]
    public async Task Changing_a_pending_email_keeps_the_account_and_expires_codes_for_the_old_address()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = new ServerAccounts(fixture.Database, fixture.Clock, fixture.Faults);
        var original = new Credentials("pending@example.test", "test-password", "Nový používateľ");
        var registration = await accounts.RegisterAsync(original, ct);
        var pending = accounts.ForAccess(registration.Tokens.AccessToken);
        var oldVerificationCode = (await pending.RequestVerificationAsync(ct)).DemoCode!;
        var oldResetCode = (await accounts.RequestPasswordResetAsync(original.Email, ct)).DemoCode!;

        var collision = await Assert.ThrowsAsync<GymException>(() => pending.ChangeVerificationEmailAsync("martin@example.test", ct));
        Assert.Equal(ErrorCode.Conflict, collision.Code);
        Assert.Equal(original.Email, (await pending.GetSessionAsync(ct))!.Person.Email);

        var change = await pending.ChangeVerificationEmailAsync("  Corrected@Example.test  ", ct);
        var updated = Assert.IsType<Session>(await pending.GetSessionAsync(ct));
        Assert.Equal(registration.Session.Person.Id, updated.Person.Id);
        Assert.Equal("corrected@example.test", updated.Person.Email);
        Assert.False(updated.Verified);
        await Assert.ThrowsAsync<GymException>(() => pending.VerifyEmailAsync(oldVerificationCode, ct));
        await Assert.ThrowsAsync<GymException>(() => accounts.ResetPasswordAsync(oldResetCode, "test-password-2", ct));
        await Assert.ThrowsAsync<GymException>(() => accounts.SignInAsync(original, ct));
        Assert.Equal(updated.Person.Id, (await accounts.SignInAsync(original with { Email = updated.Person.Email }, ct)).Session.Person.Id);
        await pending.VerifyEmailAsync(change.DemoCode!, ct);
        var locked = await Assert.ThrowsAsync<GymException>(() => pending.ChangeVerificationEmailAsync("another@example.test", ct));
        Assert.Equal(ErrorCode.Forbidden, locked.Code);
    }

    [Fact]
    public async Task Refresh_rotates_both_tokens_and_reset_revokes_every_session_for_the_account()
    {
        await using var fixture = new DemoFixture();
        var ct = TestContext.Current.CancellationToken;
        var accounts = new ServerAccounts(fixture.Database, fixture.Clock, fixture.Faults);
        var credentials = new Credentials("martin@example.test", DemoSeed.Password);
        var first = await accounts.SignInAsync(credentials, ct);
        fixture.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Null(await accounts.IdentifyAsync(first.Tokens.AccessToken, ct));

        var rotated = await accounts.RefreshAsync(first.Tokens.RefreshToken, ct);
        Assert.NotEqual(first.Tokens.AccessToken, rotated.AccessToken);
        Assert.NotEqual(first.Tokens.RefreshToken, rotated.RefreshToken);
        Assert.Equal(DemoSeed.Member, (await accounts.IdentifyAsync(rotated.AccessToken, ct))!.Person.Id);
        await Assert.ThrowsAsync<GymException>(() => accounts.RefreshAsync(first.Tokens.RefreshToken, ct));

        var second = await accounts.SignInAsync(credentials, ct);
        var unrelated = await accounts.SignInAsync(new("lucia@example.test", DemoSeed.Password), ct);
        var code = (await accounts.RequestPasswordResetAsync(credentials.Email, ct)).DemoCode!;
        await accounts.ResetPasswordAsync(code, "different-password", ct);
        Assert.Null(await accounts.IdentifyAsync(rotated.AccessToken, ct));
        Assert.Null(await accounts.IdentifyAsync(second.Tokens.AccessToken, ct));
        Assert.NotNull(await accounts.IdentifyAsync(unrelated.Tokens.AccessToken, ct));
        await Assert.ThrowsAsync<GymException>(() => accounts.RefreshAsync(rotated.RefreshToken, ct));
        await Assert.ThrowsAsync<GymException>(() => accounts.SignInAsync(credentials, ct));
        Assert.Equal(DemoSeed.Member, (await accounts.SignInAsync(credentials with { Password = "different-password" }, ct)).Session.Person.Id);
    }
}
