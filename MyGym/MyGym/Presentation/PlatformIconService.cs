namespace MyGym.Presentation;

public sealed class PlatformIconService : IAppIconService
{
    private readonly SemaphoreSlim _iconChanges = new(1);
#if ANDROID
    private static string? _obsoleteLauncher;

    // Aliases target the short-lived LauncherActivity in a separate task;
    // the stable MainActivity task is never disabled by an icon change.
    internal static void CommitPendingIcon()
    {
        var obsolete = Interlocked.Exchange(ref _obsoleteLauncher, null);
        if (obsolete is null) return;
        try
        {
            var context = Android.App.Application.Context;
            using var component = new Android.Content.ComponentName(context.PackageName!, obsolete);
            context.PackageManager!.SetComponentEnabledSetting(component,
                Android.Content.PM.ComponentEnabledState.Disabled, Android.Content.PM.ComponentEnableOption.DontKillApp);
        }
        catch { _obsoleteLauncher = obsolete; throw; }
    }
#endif

    public async Task ApplyAsync(string key)
    {
        await _iconChanges.WaitAsync();
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() => ApplyPlatformAsync(key == "century"));
        }
        finally { _iconChanges.Release(); }
    }

    private static Task ApplyPlatformAsync(bool century)
    {
#if IOS
        var application = UIKit.UIApplication.SharedApplication;
        if (!application.SupportsAlternateIcons)
            return Task.CompletedTask;
        var name = century ? "Century" : null;
        if (application.AlternateIconName == name)
            return Task.CompletedTask;
        return application.SetAlternateIconNameAsync(name);
#elif ANDROID
        var context = Android.App.Application.Context;
        var manager = context.PackageManager ?? throw new InvalidOperationException();
        var package = context.PackageName!;
        using var requested = new Android.Content.ComponentName(package, package + (century ? ".CenturyLauncher" : ".MyGymLauncher"));
        using var opposite = new Android.Content.ComponentName(package, package + (century ? ".MyGymLauncher" : ".CenturyLauncher"));
        var requestedState = manager.GetComponentEnabledSetting(requested);
        var oppositeState = manager.GetComponentEnabledSetting(opposite);
        var requestedEnabled = requestedState == Android.Content.PM.ComponentEnabledState.Enabled ||
            requestedState == Android.Content.PM.ComponentEnabledState.Default && !century;
        var oppositeEnabled = oppositeState == Android.Content.PM.ComponentEnabledState.Enabled ||
            oppositeState == Android.Content.PM.ComponentEnabledState.Default && century;
        if (!requestedEnabled)
            manager.SetComponentEnabledSetting(requested, Android.Content.PM.ComponentEnabledState.Enabled,
                Android.Content.PM.ComponentEnableOption.DontKillApp);
        _obsoleteLauncher = oppositeEnabled ? opposite.ClassName : null;
        CommitPendingIcon();
        return Task.CompletedTask;
#else
        return Task.CompletedTask;
#endif
    }
}
