using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow(
    IDataStartup startup, IIdentityService identity, IGymContextService gyms, IMembershipService memberships,
    IVisitService visits, IBookingService bookings, ICatalogService catalog, ICatalogAdminService catalogAdmin,
    IPlanService plans, IWorkoutService workouts, ICoachingService coaching, IDelegatedGymService delegated,
    INotificationService notifications, WorkoutRuntime runtime, TimeProvider clock, ThemeManager theme,
    IAppIconService icons, IExerciseMediaService media, AppMode mode, IEnumerable<IDemoTools> demoTools,
    SocialSignInCoordinator socialSignIn, IEnumerable<IEntrySimulation> entrySimulations)
{
    private Window? _window;
    private Session? _session;
    private Gym? _gym;
    private readonly SemaphoreSlim _change = new(1);
    private bool _navigating;
    private int _generation;
    private bool _coachingMode;
    private Person? _client;
    private string? _iconWarning;
    private Guid? _draftOwner;
    private PendingSwitch? _pendingSwitch;
    private Ui UI => new(Foreground);
    private Session Session => _session ?? throw new GymException(ErrorCode.Unauthorized, "SignInRequired");
    private Gym Gym => _gym ?? throw new GymException(ErrorCode.Forbidden, "GymAccessRequired");
    private IDemoTools? Demo => demoTools.SingleOrDefault();
    private IEntrySimulation? EntrySimulation => entrySimulations.SingleOrDefault();
    private DateTimeOffset Now => mode.PreviewNow ?? clock.GetUtcNow();
    private Guid Owner => _client?.Id ?? Session.Person.Id;

    internal Window CreateWindow()
    {
        _window = new Window(new ContentPage());
        _window.Stopped += (_, _) =>
        {
            _windowStopped = true;
            ResetNearbyEntry();
            (Foreground() as FeaturePage)?.ToggleMedia(false);
        };
        _window.Resumed += (_, _) =>
        {
            _windowStopped = false;
            if (Foreground() is not FeaturePage page)
                return;
            page.ToggleMedia(true);
            if (_window.Page is AppShell shell)
            {
                shell.InvalidateTabs();
                if (!page.HasPanel)
                    _ = page.PrepareTabAsync();
            }
            else
                _ = OfferNearbyEntryAsync(page);
        };
        SetRoot(new FeaturePage("MyGym", UI, async ct =>
        {
            await startup.InitializeAsync(ct);
            await BootstrapAsync();
            return new FeatureContent(Ui.Stack());
        }));
        return _window;
    }

    private Page? Foreground()
    {
        var root = _window?.Page;
        var modal = root?.Navigation.ModalStack.LastOrDefault();
        return modal switch
        {
            NavigationPage nav => nav.CurrentPage,
            not null => modal,
            _ => root switch
            {
                Shell shell => shell.CurrentPage,
                NavigationPage nav => nav.CurrentPage,
                _ => root
            }
        };
    }

    private async Task NavigateAsync(Func<Task> transition)
    {
        if (_navigating)
            return;

        _navigating = true;
        try { await transition(); }
        finally { _navigating = false; }
    }

    private Task PushAsync(FeaturePage page) => NavigateAsync(async () =>
    {
        var root = _window?.Page ?? throw new InvalidOperationException("No active window.");
        page.SetBackAction(BackAsync);
        if (root.Navigation.ModalStack.LastOrDefault() is NavigationPage modal)
        {
            await modal.PushAsync(page);
            return;
        }

        if (page.KeepsTabBar && root is AppShell shell)
            shell.AttachTabBar(page, shell.ActiveTab);
        await root.Navigation.PushAsync(page);
    });

    private Task BackAsync() => NavigateAsync(async () =>
    {
        if (Foreground()?.Navigation is { } navigation && navigation.NavigationStack.Count > 1)
            await navigation.PopAsync();
    });

    private Task SelectTabAsync(MainTab tab) =>
        _window?.Page is AppShell shell ? shell.SelectTabAsync(tab, shell.CurrentPage) : Task.CompletedTask;

    private Task WorkoutModalAsync(FeaturePage page) => NavigateAsync(async () =>
    {
        (_window?.Page as AppShell)?.InvalidateTabs();
        page.SetBackAction(CloseWorkoutAsync);
        await _window!.Page!.Navigation.PushModalAsync(new NavigationPage(page));
#if ANDROID
        page.Dispatcher.Dispatch(() =>
        {
            if (page.Handler?.PlatformView is not global::Android.Views.View view ||
                AndroidX.Core.View.ViewCompat.GetWindowInsetsController(view) is not { } controller)
                return;
            controller.SystemBarsBehavior = AndroidX.Core.View.WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
            controller.Hide(AndroidX.Core.View.WindowInsetsCompat.Type.StatusBars());
        });
#endif
    });

    private Task CloseWorkoutAsync() => NavigateAsync(async () =>
    {
        (_window?.Page as AppShell)?.InvalidateTabs();
        if (_window?.Page?.Navigation is { } navigation && navigation.ModalStack.Count > 0)
            await navigation.PopModalAsync();
    });

    private void SetRoot(Page page)
    {
        (_window?.Page as AppShell)?.StopLoading();
        ++_generation;
        ResetNearbyEntry();
        _window!.Page = page;
    }

    private async Task BootstrapAsync(string? verificationCode = null)
    {
        var session = await identity.GetSessionAsync();
        var available = session is { Verified: true } ? await gyms.SearchGymsAsync("") : [];
        (_window?.Page as AppShell)?.StopLoading();
        if (session?.Person.Id != _session?.Person.Id)
        {
            _coachingMode = false;
            _client = null;
            _draftOwner = null;
            _pendingSwitch = null;
            _browseFilters = new();
            _catalogShowsEquipment = false;
            _assignedTab = null;
        }
        _session = session;
        _gym = null;
        if (_session is null)
        {
            await theme.ApplyAsync(null);
            var auth = new AuthViewModel(identity, BootstrapAsync, ShowResetAsync, async provider =>
            {
                if (!mode.SimulatesAccounts)
                    return await socialSignIn.AuthenticateAsync(provider, link: false);

                if (!await UI.ConfirmAsync("DemoProvider", $"{Texts.Get("ProviderSimulation")} {provider}", "Continue"))
                    return false;
                await identity.ProviderSignInAsync(provider, null);
                return true;
            });
            SetRoot(new NavigationPage(new AuthPage(auth)));
            NavigationPage.SetHasNavigationBar(Foreground()!, false);
            return;
        }
        if (!_session.Verified)
        {
            await theme.ApplyAsync(null);
            SetRoot(new NavigationPage(new EmailVerificationPage(identity, _session.Person.Email, mode.SimulatesAccounts,
                verificationCode, () => BootstrapAsync(), SignOutAsync)));
            return;
        }
        if (_session.GymId is { } id && available.FirstOrDefault(gym => gym.Id == id) is { Access: AccessStatus.Approved } active)
        {
            _gym = active;
            if ((active.Permissions & Permission.Coach) == 0)
            {
                _coachingMode = false;
                _client = null;
            }
            await theme.ApplyAsync(id);
            ShowShell();
            await UpdateIconAsync(active);
            return;
        }

        await theme.ApplyAsync(null);
        var pending = available.FirstOrDefault(gym => gym.Id == _session.GymId);
        SetRoot(new NavigationPage(pending is { Access: not AccessStatus.None } ? AccessPage(pending.Id) : GymPickerPage()));
    }

    private void ShowShell()
    {
        var reads = new TabReads(gyms, visits, notifications, plans, Gym, Session.Person.Id);
        SetRoot(new AppShell(UI, (tab, lifetime) => BuildTab(tab, reads, lifetime),
            _coachingMode, NavigateAsync, reads.Invalidate));
    }

    private void ReopenTabContext() => SetRoot(new FeaturePage("MyGym", UI, async _ =>
    {
        await BootstrapAsync();
        return new FeatureContent(Ui.Stack());
    }));

    private async Task UpdateIconAsync(Gym gym)
    {
        try
        {
            await icons.ApplyAsync(gym.IconKey);
            _iconWarning = null;
        }
        catch (Exception)
        {
            _iconWarning = Texts.Get("IconFailed");
        }
    }

    private FeaturePage Page(string title, Func<CancellationToken, Task<View>> build, bool tabs = false) =>
        LayoutPage(title, async ct => new FeatureContent(FeaturePage.Scroll(await build(ct)), UseBodyHeading: true), tabs);

    private FeaturePage LayoutPage(string title, Func<CancellationToken, Task<FeatureContent>> build, bool tabs = false)
    {
        return new FeaturePage(title, UI, async cancellation =>
        {
            var epoch = _generation;
            var user = _session?.Person.Id;
            var view = await build(cancellation);
            if (epoch != _generation || user != _session?.Person.Id)
                throw new OperationCanceledException(cancellation);
            if (tabs && _window?.Page is AppShell shell && shell.Navigation.ModalStack.Count == 0)
                view = view with { Strip = await SessionStripAsync(cancellation, showWorkout: shell.ActiveTab != MainTab.Training) };
            return view;
        }) { KeepsTabBar = tabs, ShowsTopAccent = _gym?.Access == AccessStatus.Approved };
    }

    private FeaturePage StaticPage(string title, Func<View> build, bool tabs = false) => Page(title, _ => Task.FromResult(build()), tabs: tabs);

    private Task ShowResetAsync()
    {
        var page = StaticPage("ResetPassword", () =>
        {
            var email = Ui.Entry("E-mail", keyboard: Keyboard.Email);
            var code = Ui.Entry("VerificationCode");
            var password = Ui.Entry("NewPassword");
            password.IsPassword = true;
            var state = Ui.Label("");
            return Ui.Stack(Ui.Label("ResetPassword", 29, true), Ui.Card(Ui.Stack(email,
                UI.Button("SendCode", async () =>
                {
                    var action = await identity.RequestPasswordResetAsync(email.Text ?? "");
                    state.Text = Texts.Get(action.Message);
                    code.Text = action.DemoCode;
                }, true), state, code, password,
                UI.Button("SavePassword", async () =>
                {
                    await identity.ResetPasswordAsync(code.Text ?? "", password.Text ?? "");
                    await UI.NoticeAsync("Password", "PasswordSaved");
                    await BackAsync();
                }))));
        });
        return PushAsync(page);
    }

    private FeaturePage GymPickerPage()
    {
        var query = "";
        var favorites = false;
        Guid? selected = _session?.GymId;
        Action? refreshCardPalettes = null;
        FeaturePage? page = null;
        page = LayoutPage("ChooseGym", async ct =>
        {
            var matches = await gyms.SearchGymsAsync(query, ct);
            var search = Ui.Entry("Názov alebo mesto", query, Keyboard.Create(KeyboardFlags.CapitalizeSentence));
            search.MinimumHeightRequest = 44;
            search.VerticalTextAlignment = TextAlignment.Center;
            search.ReturnType = ReturnType.Search;
            search.Completed += async (_, _) => { query = search.Text ?? ""; await page!.ReloadAsync(); };
            var searchRow = new Grid { ColumnDefinitions = [new(22), new(GridLength.Star)], ColumnSpacing = 8 };
            searchRow.Add(Ui.Icon("Search", 22, "Muted")); searchRow.Add(search, 1);
            var searchField = Ui.Card(searchRow, 0, outlined: false);
            searchField.Padding = new Thickness(12, 0);
            var empty = Ui.Label("NoGyms");
            var tiles = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 10, RowSpacing = 10 };
            var cards = new List<(Gym Gym, Border Tile, View Content, View Check)>();
            var proceed = UI.Button("Continue", () => selected is { } id ? SelectGymAsync(id) : Task.CompletedTask, true);
            proceed.Margin = new Thickness(20, 6, 20, 14);
            var segments = UI.PillSegments("Všetky", "Obľúbené", favorites, value =>
            {
                if (favorites != value)
                {
                    favorites = value;
                    RenderTiles();
                }
                return Task.CompletedTask;
            }, accentSelection: true);
            var stack = Ui.Stack(Ui.Brand(), Ui.Label("Vyber fitko", 32, true), searchField, segments, empty, tiles);
            refreshCardPalettes = () =>
            {
                foreach (var card in cards)
                    ThemeManager.ApplyGymPickerCardPalette(card.Tile, card.Gym);
            };
            RenderTiles();
            return new FeatureContent(FeaturePage.Scroll(stack), Footer: proceed);

            void RenderTiles()
            {
                var list = favorites ? matches.Where(gym => gym.Favorite).ToArray() : matches;
                tiles.Children.Clear();
                tiles.RowDefinitions.Clear();
                cards.Clear();
                empty.IsVisible = list.Length == 0;
                tiles.IsVisible = list.Length != 0;
                for (var i = 0; i < list.Length; i++)
                {
                    var gym = list[i];
                    if (i % 2 == 0) tiles.RowDefinitions.Add(new(GridLength.Auto));
                    var star = UI.IconButton("Star", gym.Favorite ? "RemoveFavorite" : "AddFavorite", async () =>
                    {
                        await gyms.SetGymFavoriteAsync(gym.Id, !gym.Favorite);
                        await page!.ReloadAsync();
                    }, color: gym.Favorite ? "Accent" : "Text");
                    star.HorizontalOptions = LayoutOptions.End;
                    star.VerticalOptions = LayoutOptions.Start;

                    var logo = Ui.GymLogo(gym.IconKey, 104);
                    logo.HorizontalOptions = LayoutOptions.Center;
                    logo.VerticalOptions = LayoutOptions.Center;
                    logo.Margin = new Thickness(0, 20, 0, 0);
                    var check = new Border
                    {
                        Content = Ui.Icon("Check", 11, "OnAccent"), WidthRequest = 18, HeightRequest = 18,
                        StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 9 },
                        VerticalOptions = LayoutOptions.Center
                    };
                    check.SetDynamicResource(VisualElement.BackgroundColorProperty, "Accent");
                    var city = Ui.Label(gym.Address.Split('·').Last().Trim(), 14, muted: true);
                    var cityRow = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 4 };
                    cityRow.Add(city);
                    cityRow.Add(check, 1);
                    var caption = Ui.Stack(Ui.Label(gym.Name, 17, true), cityRow);
                    caption.Spacing = 2;
                    caption.Padding = new Thickness(14, 0, 14, 14);

                    var content = new Grid { RowDefinitions = [new(GridLength.Star), new(GridLength.Auto)], MinimumHeightRequest = 196 };
                    content.Add(logo);
                    content.Add(caption, 0, 1);
                    var hitAreas = new Grid { Children = { content, star } };
                    var tile = Ui.Card(hitAreas, 0, outlined: false);
                    ThemeManager.ApplyGymPickerCardPalette(tile, gym);
                    UI.Tap(content, gym.Name, () =>
                    {
                        selected = gym.Id;
                        UpdateSelection();
                        return Task.CompletedTask;
                    }, tile);
                    cards.Add((gym, tile, content, check));
                    tiles.Add(tile, i % 2, i / 2);
                }
                UpdateSelection();
            }

            void UpdateSelection()
            {
                proceed.IsEnabled = selected.HasValue;
                foreach (var card in cards)
                {
                    var isSelected = selected == card.Gym.Id;
                    card.Check.IsVisible = isSelected;
                    SemanticProperties.SetDescription(card.Content, isSelected ? $"{card.Gym.Name}, vybrané fitko" : card.Gym.Name);
                }
            }
        });
        page.ShowsHeaderTitle = false;
        ThemeManager.ApplyGymPickerPalette(page);
        var pickerPage = page;
        var app = Microsoft.Maui.Controls.Application.Current!;
        pickerPage.Loaded += (_, _) =>
        {
            RefreshPickerPalette(null, null);
            app.RequestedThemeChanged += RefreshPickerPalette;
        };
        pickerPage.Unloaded += (_, _) => app.RequestedThemeChanged -= RefreshPickerPalette;
        return page;

        void RefreshPickerPalette(object? sender, AppThemeChangedEventArgs? args)
        {
            ThemeManager.ApplyGymPickerPalette(pickerPage);
            refreshCardPalettes?.Invoke();
        }
    }

    private FeaturePage AccessPage(Guid gymId)
    {
        FeaturePage? page = null;
        page = Page("Access", async ct =>
        {
            var gym = (await gyms.SearchGymsAsync("", ct)).FirstOrDefault(g => g.Id == gymId)
                ?? throw new GymException(ErrorCode.NotFound, "GymNotFound");
            return Ui.Stack(Ui.Label(gym.Name, 30, true), Ui.Card(Ui.Stack(
                Ui.Label(gym.Access == AccessStatus.Approved ? "AccessApproved" : gym.Access.ToString(), 19, true),
                UI.Button(gym.Access == AccessStatus.Approved ? "SelectGym" : "CheckAccess",
                    gym.Access == AccessStatus.Approved ? () => SelectGymAsync(gym.Id) : page!.ReloadAsync, true))),
                UI.Button("ChooseGym", () => PushAsync(GymPickerPage())), UI.Button("SignOut", SignOutAsync));
        });
        return page;
    }

    private async Task SelectGymAsync(Guid newGym)
    {
        if (!await _change.WaitAsync(0)) return;
        try
        {
            var target = await gyms.RequestAccessAsync(newGym);
            if (target.Access != AccessStatus.Approved)
            {
                await PushAsync(AccessPage(target.Id));
                return;
            }
            if (Session.GymId != newGym || _gym is null)
            {
                WorkoutDraft? draft = null;
                if (_gym is not null && Session.GymId == _gym.Id)
                {
                    try { draft = await runtime.ResumeAsync(_draftOwner ?? Owner); }
                    catch (GymException error) when (error.Code == ErrorCode.Revoked) { _draftOwner = null; }
                    if (draft is null && Owner != Session.Person.Id)
                        draft = await runtime.ResumeAsync(Session.Person.Id);
                }
                if (draft is not null && draft.GymId == Session.GymId)
                {
                    await runtime.FinishAsync(draft, newGym);
                    await ShowAwardsAsync(draft);
                }
                else
                {
                    if (_pendingSwitch is { } pending)
                    {
                        if (await gyms.FindOperationAsync(pending.Operation, default) is null && pending.Target != newGym)
                            throw new GymException(ErrorCode.OperationPending, "OperationPending");
                    }
                    var requested = _pendingSwitch?.Target == newGym ? _pendingSwitch! : new PendingSwitch(newGym, Guid.NewGuid());
                    _pendingSwitch = requested;
                    try { await gyms.SwitchAsync(new(requested.Operation, newGym, null)); }
                    catch (GymException error) when (error.Code is not (ErrorCode.OperationPending or ErrorCode.Unavailable)) { _pendingSwitch = null; throw; }
                    _pendingSwitch = null;
                }
            }
            _client = null;
            _draftOwner = null;
            await BootstrapAsync();
        }
        finally { _change.Release(); }
    }

    private async Task SignOutAsync()
    {
        try { await identity.SignOutAsync(); }
        finally { await BootstrapAsync(); }
    }

    private sealed record PendingSwitch(Guid Target, Guid Operation);
}

public sealed record AppMode(DataMode Mode, DateTimeOffset? PreviewNow = null)
{
    public bool IsDemo => Mode == DataMode.DemoLocal;
    public bool SimulatesAccounts => Mode is DataMode.DemoLocal or DataMode.LocalApi;
}

public interface IAppIconService
{
    Task ApplyAsync(string key);
}
