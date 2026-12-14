using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;
using MyGym.Presentation;
using UIKit;

namespace MyGym.Platforms.iOS;

internal sealed class MyGymShellRenderer : ShellRenderer
{
    protected override IShellItemRenderer CreateShellItemRenderer(ShellItem item) =>
        new TabRenderer(this) { ShellItem = item };

    protected override IShellTabBarAppearanceTracker CreateTabBarAppearanceTracker() =>
        new GlassAppearance();

    private sealed class TabRenderer : ShellItemRenderer
    {
        private readonly AppShell? _shell;

        internal TabRenderer(IShellContext context) : base(context) => _shell = context.Shell as AppShell;

        public override void ViewDidLoad()
        {
            base.ViewDidLoad();
            if (!AppShell.UsesNativeTabBar || _shell is not { } shell)
                return;

            var select = ShouldSelectViewController;
            ShouldSelectViewController = (controller, candidate) =>
            {
                if (candidate is not IShellSectionRenderer section ||
                    !Enum.TryParse<MainTab>(section.ShellSection.Route, true, out var tab))
                    return select?.Invoke(controller, candidate) ?? true;

                if (section.ShellSection.IsEnabled && shell.CurrentPage is { } source)
                {
                    // Leave UIKit's selection callback before changing its Shell stack.
                    CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(async () => await shell.SelectTabAsync(tab, source));
                }
                return false;
            };
        }
    }

    private sealed class GlassAppearance : ShellTabBarAppearanceTracker
    {
        public override void SetAppearance(UITabBarController controller, ShellAppearance appearance)
        {
            base.SetAppearance(controller, appearance);
            if (!OperatingSystem.IsIOSVersionAtLeast(26))
                return;

            var tabBar = controller.TabBar;
            var style = tabBar.StandardAppearance;
            style.ConfigureWithDefaultBackground();
            style.ShadowColor = UIColor.Clear;
            tabBar.StandardAppearance = style;
            tabBar.ScrollEdgeAppearance = style;
            tabBar.BackgroundColor = UIColor.Clear;
            tabBar.BarTintColor = UIColor.Clear;
            tabBar.Translucent = true;
            if (controller.View is { } view)
                view.BackgroundColor = UIColor.Clear;
        }
    }
}
