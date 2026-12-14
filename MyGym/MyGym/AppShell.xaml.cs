using MyGym.Presentation;

namespace MyGym;

public partial class AppShell : Shell
{
    private readonly Ui _ui;
    private readonly Func<Func<Task>, Task> _navigate;
    private readonly Func<MainTab, CancellationToken, FeaturePage> _createPage;
    private readonly Action _invalidateReads;
    private static readonly MainTab[] Tabs = Enum.GetValues<MainTab>();
    private readonly Dictionary<MainTab, FeaturePage> _roots = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly bool _coaching;
    private bool _warmupStarted;

    internal static bool UsesNativeTabBar => OperatingSystem.IsIOSVersionAtLeast(26);

    internal AppShell(Ui ui, Func<MainTab, CancellationToken, FeaturePage> createPage, bool coaching,
        Func<Func<Task>, Task> navigate, Action invalidateReads)
    {
        InitializeComponent();
        _ui = ui;
        _navigate = navigate;
        _createPage = createPage;
        _invalidateReads = invalidateReads;
        _coaching = coaching;
        SetTabBarIsVisible(this, UsesNativeTabBar);
        var bar = new TabBar { Route = "main" };
        foreach (var key in Tabs)
        {
            var title = TabTitle(key);
            var icon = RootTabBar.IconSource(key, coaching);
            var tab = new Tab { Route = TabRoute(key), Title = title, Icon = icon };
            var content = new ShellContent
            {
                Title = title, Route = "root", Icon = icon,
                ContentTemplate = new DataTemplate(() => TabRoot(key))
            };
            tab.Items.Add(content);
            bar.Items.Add(tab);
        }
        Items.Add(bar);
        Loaded += (_, _) => StartWarmup();
    }

    private FeaturePage TabRoot(MainTab tab)
    {
        if (_roots.TryGetValue(tab, out var existing))
            return existing;
        var page = _createPage(tab, _lifetime.Token);
        page.KeepTabContent(_lifetime.Token, InvalidateTabs);
        AttachTabBar(page, tab);
#if IOS
        page.AttachTabSwipe(step => SwipeDestination(page, step) is not null,
            step => SwipeDestination(page, step) is { } destination ? SelectTabAsync(destination, page) : Task.CompletedTask);
#endif
        _roots.Add(tab, page);
        return page;
    }

    private void StartWarmup()
    {
        if (_warmupStarted || _lifetime.IsCancellationRequested)
            return;
        _warmupStarted = true;
        Dispatcher.Dispatch(() => _ = WarmTabsAsync());
    }

    private async Task WarmTabsAsync()
    {
        // Home loads on appearance. Start Training next, then prepare the remaining roots.
        foreach (var tab in Tabs.Where(tab => tab != MainTab.Home))
        {
            if (_lifetime.IsCancellationRequested)
                return;
            await TabRoot(tab).PrepareTabAsync();
        }
    }

    internal void InvalidateTabs()
    {
        _invalidateReads();
        foreach (var page in _roots.Values)
            page.InvalidateTab();
    }

    internal void StopLoading() => _lifetime.Cancel();

    protected override void OnNavigating(ShellNavigatingEventArgs args)
    {
        if (args.Source is ShellNavigationSource.Pop or ShellNavigationSource.PopToRoot &&
            CurrentPage != SwipeRoot())
            InvalidateTabs();
        base.OnNavigating(args);
    }

    private string TabTitle(MainTab tab) => _coaching && tab == MainTab.Home ? "Klienti" : Texts.Get(tab.ToString());
    private static string TabRoute(MainTab tab) => tab.ToString().ToLowerInvariant();

    internal MainTab ActiveTab =>
        Enum.TryParse<MainTab>(CurrentItem?.CurrentItem?.Route, true, out var tab) ? tab : MainTab.Home;

    internal FeaturePage? SwipeRoot() => !_lifetime.IsCancellationRequested &&
        Window?.Page == this && Navigation.ModalStack.Count == 0 &&
        _roots.TryGetValue(ActiveTab, out var root) && CurrentPage == root && !root.HasPanel ? root : null;

    internal MainTab? SwipeDestination(FeaturePage source, int step)
    {
        var index = Array.IndexOf(Tabs, ActiveTab) + step;
        return SwipeRoot() == source && index >= 0 && index < Tabs.Length ? Tabs[index] : null;
    }

    internal void AttachTabBar(FeaturePage page, MainTab tab)
    {
        var bar = UsesNativeTabBar ? null : RootTabBar.Create(page.BackdropRoot, tab, _coaching, TabTitle, _ui,
            key => SelectTabAsync(key, page));
        page.SetTabBar(UsesNativeTabBar, bar);
    }

    internal Task SelectTabAsync(MainTab tab, Page? source) => _ui.GuardAsync(() => _navigate(async () =>
    {
        if (_lifetime.IsCancellationRequested || source is null || Window?.Page != this ||
            CurrentPage != source || Navigation.ModalStack.Count != 0 ||
            source is FeaturePage { HasPanel: true })
            return;

        if (tab == ActiveTab)
        {
            if (source.Navigation.NavigationStack.Count > 1)
                await source.Navigation.PopToRootAsync();
            return;
        }

        if (!_roots.TryGetValue(ActiveTab, out var activeRoot) || !ReferenceEquals(activeRoot, source))
            InvalidateTabs();
        _ = TabRoot(tab).PrepareTabAsync();
        await GoToAsync($"//main/{TabRoute(tab)}/root", animate: false);
    }));
}

