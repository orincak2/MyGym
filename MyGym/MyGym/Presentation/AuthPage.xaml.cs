using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyGym.Core;

namespace MyGym.Presentation;

public partial class AuthPage : ContentPage
{
    internal AuthPage(AuthViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        AuthPanel.MinimumHeightRequest = Math.Max(0, height - 175);
    }
}

public sealed partial class AuthViewModel : ObservableObject
{
    private readonly IIdentityService _identity;
    private readonly Func<string?, Task> _continue;
    private readonly Func<Task> _reset;
    private readonly Func<Provider, Task<bool>> _provider;
    private string _email = "", _name = "", _password = "", _confirmation = "", _error = "";
    private bool _registering, _hidePassword = true, _hideConfirmation = true;
    public string Email { get => _email; set => SetProperty(ref _email, value ?? ""); }
    public string Name { get => _name; set => SetProperty(ref _name, value ?? ""); }
    public string Password { get => _password; set => SetProperty(ref _password, value ?? ""); }
    public string Confirmation { get => _confirmation; set => SetProperty(ref _confirmation, value ?? ""); }
    public bool Registering
    {
        get => _registering;
        set { if (SetProperty(ref _registering, value)) UpdateAuthLabels(); }
    }
    public bool HidePassword
    {
        get => _hidePassword;
        set { if (SetProperty(ref _hidePassword, value)) OnPropertyChanged(nameof(PasswordAction)); }
    }
    public bool HideConfirmation
    {
        get => _hideConfirmation;
        set { if (SetProperty(ref _hideConfirmation, value)) OnPropertyChanged(nameof(ConfirmationAction)); }
    }
    public string Error
    {
        get => _error;
        set { if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(HasError)); }
    }

    public bool HasError => Error.Length > 0;
    public bool SigningIn => !Registering;
    public bool AppleAvailable => OperatingSystem.IsIOS();
    public string Heading => Texts.Get(Registering ? "RegisterTitle" : "Welcome");
    public string SubmitLabel => Texts.Get(Registering ? "Register" : "SignIn");
    public string ChangeLabel => Texts.Get(Registering ? "HaveAccount" : "NeedAccount");
    public string ProviderLabel => Texts.Get(Registering ? "RegisterVia" : "SignInVia");
    public string PasswordAction => Texts.Get(HidePassword ? "Show" : "Hide");
    public string ConfirmationAction => Texts.Get(HideConfirmation ? "ShowPasswordConfirmation" : "HidePasswordConfirmation");
    public string NameLabel => Texts.Get("FullName");
    public string PasswordLabel => Texts.Get("Password");
    public string ConfirmationLabel => Texts.Get("PasswordAgain");
    public string ForgotLabel => Texts.Get("ForgotPassword");

    internal AuthViewModel(IIdentityService identity, Func<string?, Task> next, Func<Task> reset, Func<Provider, Task<bool>> provider)
    {
        _identity = identity;
        _continue = next;
        _reset = reset;
        _provider = provider;
    }

    private void UpdateAuthLabels()
    {
        OnPropertyChanged(nameof(SigningIn));
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(SubmitLabel));
        OnPropertyChanged(nameof(ChangeLabel));
        OnPropertyChanged(nameof(ProviderLabel));
    }

    [RelayCommand]
    private void Change()
    {
        Password = "";
        Confirmation = "";
        HidePassword = true;
        HideConfirmation = true;
        Error = "";
        Registering = !Registering;
    }

    [RelayCommand] private void TogglePassword() => HidePassword = !HidePassword;
    [RelayCommand] private void ToggleConfirmation() => HideConfirmation = !HideConfirmation;
    [RelayCommand] private Task ResetAsync() => RunAsync(_reset);
    [RelayCommand] private Task GoogleAsync() => ProviderAsync(Provider.Google);
    [RelayCommand] private Task AppleAsync() => ProviderAsync(Provider.Apple);
    [RelayCommand] private Task FacebookAsync() => ProviderAsync(Provider.Facebook);

    [RelayCommand] private Task SubmitAsync() => RunAsync(async () =>
    {
        var credentials = new Credentials(Email, Password, Name);
        string? code = null;
        if (Registering)
        {
            if (Password != Confirmation)
                throw new GymException(ErrorCode.Validation, "PasswordsDiffer");
            code = (await _identity.RegisterAsync(credentials)).DemoCode;
        }
        else
            await _identity.SignInAsync(credentials);
        Password = "";
        Confirmation = "";
        await _continue(code);
    });

    private Task ProviderAsync(Provider provider) => RunAsync(async () =>
    {
        if (await _provider(provider))
            await _continue(null);
    });

    private bool _busy;
    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        Error = "";
        try { await action(); }
        catch (Exception error) { Error = Texts.Error(error); }
        finally { _busy = false; }
    }
}
