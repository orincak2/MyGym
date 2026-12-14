using MyGym.Presentation;

namespace MyGym;

public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly AppFlow _flow;

    public App(AppFlow flow, ThemeManager theme)
    {
        InitializeComponent();
        _flow = flow;
        UserAppTheme = (AppTheme)Preferences.Default.Get("mygym.app.theme", (int)AppTheme.Unspecified);
        theme.Refresh();
        RequestedThemeChanged += (_, _) => theme.Refresh();
    }

    protected override Window CreateWindow(IActivationState? activationState) => _flow.CreateWindow();
}

