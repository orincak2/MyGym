using MyGym.Core;

namespace MyGym.Presentation;

public partial class EmailVerificationPage : ContentPage
{
    private readonly IIdentityService _identity;
    private readonly Ui _ui;
    private readonly bool _isDemo;
    private readonly Func<Task> _reloadAccount;
    private readonly Func<Task> _signOut;
    private string? _demoCode;
    private bool _busy;

    internal EmailVerificationPage(IIdentityService identity, string email, bool isDemo, string? demoCode,
        Func<Task> reloadAccount, Func<Task> signOut)
    {
        _identity = identity;
        _ui = new(() => this);
        _isDemo = isDemo;
        _demoCode = isDemo ? demoCode : null;
        _reloadAccount = reloadAccount;
        _signOut = signOut;
        InitializeComponent();

        Title = Texts.Get("VerificationHeading");
        Heading.Text = Title;
        Instructions.Text = Texts.Get(isDemo ? "VerificationInstructionsDemo" : "VerificationInstructions");
        EmailAddress.Text = email;
        ContinueButton.Text = Texts.Get("Continue");
        ResendButton.Text = Texts.Get("VerificationResend");
        ChangeEmailButton.Text = Texts.Get("ChangeVerificationEmail");
        DemoLinkButton.Text = Texts.Get("OpenDemoVerificationLink");
        DemoLinkButton.IsVisible = isDemo;
    }

    private async void OnContinue(object? sender, EventArgs args) => await RunAsync(async () =>
    {
        if ((await _identity.GetSessionAsync())?.Verified != false)
            await _reloadAccount();
        else
            await _ui.NoticeAsync("VerificationHeading", _isDemo ? "OpenDemoVerificationLinkFirst" : "OpenVerificationLinkFirst");
    });

    private async void OnResend(object? sender, EventArgs args) => await RunAsync(async () =>
        await ShowVerificationSentAsync(await _identity.RequestVerificationAsync()));

    private async void OnChangeEmail(object? sender, EventArgs args) => await RunAsync(async () =>
    {
        var replacement = await _ui.PromptAsync("ChangeVerificationEmail", "EnterNewVerificationEmail", EmailAddress.Text, Keyboard.Email);
        if (replacement is null || string.Equals(replacement.Trim(), EmailAddress.Text, StringComparison.OrdinalIgnoreCase))
            return;

        var result = await _identity.ChangeVerificationEmailAsync(replacement);
        if (await _identity.GetSessionAsync() is not { Verified: false } session)
        {
            await _reloadAccount();
            return;
        }
        EmailAddress.Text = session.Person.Email;
        await ShowVerificationSentAsync(result);
    });

    private async void OnOpenDemoLink(object? sender, EventArgs args) => await RunAsync(async () =>
    {
        if (!_isDemo)
            return;
        if ((await _identity.GetSessionAsync())?.Verified == false)
        {
            _demoCode ??= (await _identity.RequestVerificationAsync()).DemoCode;
            await _identity.VerifyEmailAsync(_demoCode ?? throw new GymException(ErrorCode.Validation, "InvalidCode"));
        }
        await _reloadAccount();
    });

    private Task ShowVerificationSentAsync(AccountAction action)
    {
        _demoCode = _isDemo ? action.DemoCode : null;
        var message = action.Message == "AlreadyVerified" ? action.Message :
            _isDemo ? "DemoVerificationLinkReady" : "VerificationLinkSent";
        return _ui.NoticeAsync("VerificationHeading", message);
    }

    protected override bool OnBackButtonPressed()
    {
        _ = RunAsync(async () =>
        {
            if (await _ui.ConfirmAsync("SignOut", "LeaveEmailVerification", "SignOut"))
                await _signOut();
        });
        return true;
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy)
            return;
        _busy = true;
        try { await _ui.GuardAsync(action); }
        finally { _busy = false; }
    }
}
