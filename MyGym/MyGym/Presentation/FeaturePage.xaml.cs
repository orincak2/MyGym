using CommunityToolkit.Mvvm.ComponentModel;
using System.Diagnostics;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class FeatureViewModel : ObservableObject
{
    private bool _isLoading;
    public bool IsLoading { get => _isLoading; set => SetProperty(ref _isLoading, value); }
}

internal sealed record FeatureContent(View Body, View? Header = null, View? Status = null,
    View? Footer = null, View? Strip = null, View? HeaderAction = null, View? Overlay = null,
    string? Title = null, bool UseBodyHeading = false, bool ReuseScrollView = false, bool ScrollBehindHeader = false,
    string? HeaderSubtitle = null, bool ScrollBehindFooter = false, Action<FeaturePage>? PrepareOnIdle = null);

public partial class FeaturePage : ContentPage
{
    private const double TopAccentFadeDistance = 180;
    private const double FooterFadeHeight = 52;
    private readonly Func<CancellationToken, Task<FeatureContent>> _load;
    private readonly Ui _ui;
    private readonly SemaphoreSlim _loadGate = new(1);
    private readonly FeatureViewModel _model = new();
    private readonly HeaderScrollEdge _headerEdge;
    private CancellationTokenSource? _loadRequest;
    private CancellationToken? _tabLifetime;
    private Action? _invalidateTabs;
    private Task? _tabLoad;
    private long? _tabLoadedAt;
    private long _lastScrollOrTouch;
    private bool _tabTouchActive;
    private bool _hasContent;
    private Func<Task>? _back;
    private ScrollView? _scroll;
    private Layout? _overlappedScrollContent;
    private Thickness _scrollContentPadding;
    private bool _scrollBehindHeader;
    private CollectionView? _collection;
    private BoxView? _collectionClearance;
    private View? _overlay;
    private Action<FeaturePage>? _prepareOnIdle;
    private bool _appeared;
    private bool _usesNativeTabs;
    private double _previousViewportHeight;

    internal bool KeepsTabBar { get; init; }
    internal bool ShowsTopAccent { get; init; }
    internal static readonly TimeSpan TabFreshness = TimeSpan.FromSeconds(20);
    internal event Action? ContentPresented;
    internal bool ShowsHeaderTitle { get; set; } = true;
    internal Grid BackdropRoot => Root;

    internal FeaturePage(string title, Ui ui, Func<CancellationToken, Task<FeatureContent>> load)
    {
        InitializeComponent();
        Ui.Decoration(TopAccent);
        Ui.Decoration(FooterFade);
        _ui = ui;
        _load = load;
        Title = Texts.Get(title);
        BindingContext = _model;
        Shell.SetNavBarIsVisible(this, false);
        Shell.SetTabBarIsVisible(this, false);
        NavigationPage.SetHasNavigationBar(this, false);
        _headerEdge = new HeaderScrollEdge(this, TopAccent);
        Screen.Add(_headerEdge, 0, 2);
        Header.SizeChanged += (_, _) => UpdateScrollOverlap();
        FixedActions.SizeChanged += (_, _) => UpdateScrollOverlap();
        FloatingFooter.SizeChanged += (_, _) => UpdateClearance();
        Body.SizeChanged += KeepFocusedInputVisible;
        UpdateSafeArea();
        Loaded += (_, _) => { if (_appeared) StartKeyboardAvoidance(); };
        Unloaded += (_, _) => StopKeyboardAvoidance();
    }

    internal void SetBackAction(Func<Task> back) => _back = back;

    internal void KeepTabContent(CancellationToken lifetime, Action invalidateTabs)
    {
        _tabLifetime = lifetime;
        _invalidateTabs = invalidateTabs;
        var placeholder = Ui.Stack(Ui.Label(Title, 29, true), Ui.Label("Loading", 14, muted: true));
        SetBody(Scroll(placeholder));
    }

    internal void InvalidateTab()
    {
        _tabLoadedAt = null;
        _loadRequest?.Cancel();
    }

    internal void SetTabTouchActive(bool active)
    {
        _tabTouchActive = active;
        if (!active)
            _lastScrollOrTouch = Stopwatch.GetTimestamp();
    }

    private async Task WaitForTabIdleAsync(CancellationToken ct)
    {
        while (_appeared && (_tabTouchActive || Stopwatch.GetElapsedTime(_lastScrollOrTouch).TotalMilliseconds < 200))
            await Task.Delay(60, ct);
    }

    internal Task PrepareTabAsync()
    {
        if (_tabLifetime is not { IsCancellationRequested: false } ||
            _tabLoadedAt is { } stamp && Stopwatch.GetElapsedTime(stamp) < TabFreshness)
            return Task.CompletedTask;
        if (_loadRequest is { IsCancellationRequested: false } && _tabLoad is { IsCompleted: false } pending)
            return pending;
        return _tabLoad = LoadAsync(automatic: true);
    }

    internal void SetTabBar(bool native, View? bar)
    {
        _usesNativeTabs = native;
        Shell.SetTabBarIsVisible(this, native);
        SetSlot(TabHost, bar);
        UpdateSafeArea();
        UpdateFloatingFooter();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _appeared = true;
        StartKeyboardAvoidance();
        if (_tabLifetime is null)
            _ = LoadAsync();
        else
        {
            if (_hasContent)
            {
                ToggleMedia(true);
                NotifyContentPresented();
            }
            // Let Shell show its retained view before starting a refresh.
            Dispatcher.Dispatch(() => { if (_appeared) _ = PrepareTabAsync(); });
        }
    }

    protected override void OnDisappearing()
    {
        _appeared = false;
        StopKeyboardAvoidance();
        if (_tabLifetime is null)
            _loadRequest?.Cancel();
        DismissSheet(restoreFocus: false);
        ToggleMedia(false);
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (HasPanel)
        {
            DismissSheet();
            return true;
        }
        if (_back is null)
            return base.OnBackButtonPressed();

        _ = _ui.GuardAsync(_back);
        return true;
    }

    public Task ReloadAsync()
    {
        if (!_appeared)
            return Task.CompletedTask;
        if (_tabLifetime is null)
            return LoadAsync();

        _invalidateTabs?.Invoke();
        return _tabLoad = LoadAsync();
    }

    private async Task LoadAsync(bool automatic = false)
    {
        var tab = _tabLifetime is not null;
        if (_tabLifetime is { IsCancellationRequested: true } || !tab && !_appeared)
            return;
        _loadRequest?.Cancel();
        using var request = _tabLifetime is { } lifetime
            ? CancellationTokenSource.CreateLinkedTokenSource(lifetime) : new CancellationTokenSource();
        _loadRequest = request;
        if (!tab)
        {
            _model.IsLoading = true;
            SetSlot(Status, null);
            ClearContent();
        }
        var acquired = false;
        try
        {
            await _loadGate.WaitAsync(request.Token);
            acquired = true;
            if (automatic && _hasContent)
                await WaitForTabIdleAsync(request.Token);
            var content = await _load(request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (automatic && _hasContent)
                await WaitForTabIdleAsync(request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (automatic && _hasContent && !ReferenceEquals(Body.Content, content.Body) &&
                _appeared && (HasPanel || Descendants(Screen).OfType<VisualElement>().Any(view => view.IsFocused &&
                    view is InputView or SearchBar or Picker)))
                return;
            Present(content);
            _hasContent = true;
            if (tab)
                _tabLoadedAt = Stopwatch.GetTimestamp();
            NotifyContentPresented();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested || !_appeared) { }
        catch (Exception error)
        {
            if (!request.IsCancellationRequested && (tab || _appeared))
            {
                if (tab && (!_hasContent ||
                    error is GymException { Code: ErrorCode.Unauthorized or ErrorCode.Forbidden or ErrorCode.Revoked }))
                {
                    _hasContent = false;
                    ClearContent();
                    var title = Ui.Label(Title, 29, true);
                    title.Margin = new Thickness(20, 12, 20, 0);
                    SetSlot(Header, title);
                }
                var retry = Ui.Stack(Ui.Label(Texts.Error(error)), _ui.Button("Retry", ReloadAsync, true));
                retry.Margin = new Thickness(20, 8);
                SetSlot(Status, retry);
                if (!Header.IsVisible && _back is not null)
                    SetSlot(Header, BackHeader(Title, null));
            }
        }
        finally
        {
            if (acquired)
                _loadGate.Release();
            if (ReferenceEquals(_loadRequest, request))
            {
                _loadRequest = null;
                _model.IsLoading = false;
            }
        }
    }

    private void ClearContent()
    {
        SetBody(null);
        SetOverlay(null);
        SetSlot(FixedActions, null);
        SetSlot(FloatingActions, null);
        SetSlot(SessionStrip, null);
        UpdateFloatingFooter();
    }

    private void NotifyContentPresented()
    {
        if (!_appeared)
            return;
        if (_prepareOnIdle is { } prepare)
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(350), async () =>
            {
                await WaitForTabIdleAsync(CancellationToken.None);
                if (!_appeared || _prepareOnIdle != prepare) return;
                _prepareOnIdle = null;
                prepare(this);
            });
        Dispatcher.Dispatch(() =>
        {
            if (_appeared && _tabLifetime is not { IsCancellationRequested: true })
                ContentPresented?.Invoke();
        });
    }

    private void Present(FeatureContent content)
    {
        View? header = content.Header;
        if (_back is not null && header is null)
        {
            var title = ShowsHeaderTitle ? content.Title ?? Title : null;
            if (ShowsHeaderTitle && content.UseBodyHeading && content.Body is ScrollView { Content: VerticalStackLayout stack }
                && stack.Children.FirstOrDefault() is Label heading)
            {
                title = heading.Text;
                stack.Children.RemoveAt(0);
            }
            header = BackHeader(title, content.HeaderAction, content.ScrollBehindHeader ? 6 : 0, content.HeaderSubtitle);
        }
        else if (_back is not null && header is not null && content.Body is CollectionView)
        {
            var combined = Ui.Stack(BackHeader(Title, content.HeaderAction), header);
            combined.Spacing = 4;
            header = combined;
        }

        SetSlot(Header, header);
        SetSlot(Status, content.Status);
        SetSlot(SessionStrip, content.Strip);
        var floating = _usesNativeTabs || TabHost.IsVisible;
        SetSlot(floating ? FloatingActions : FixedActions, content.Footer);
        var scrollBehindHeader = content.ScrollBehindHeader && header is not null && content.Status is null;
        var scrollBehindFooter = content.ScrollBehindFooter && !floating && content.Footer is not null;
        if (!ReferenceEquals(Body.Content, content.Body))
        {
            var scrollOffset = _tabLifetime is null ? 0 : _scroll?.ScrollY ?? 0;
            if (content.ReuseScrollView && _hasContent && _scroll is { } retained && content.Body is ScrollView replacement)
            {
                var children = replacement.Content;
                replacement.Content = null;
                retained.Content = children;
                SetScrollOverlap(scrollBehindHeader, scrollBehindFooter);
            }
            else
                SetBody(content.Body, scrollBehindHeader, scrollBehindFooter);
            if (scrollOffset > 0 && _scroll is { } scroll)
            {
                if (scroll.IsLoaded)
                    RestoreScroll();
                else
                    scroll.Loaded += RestoreAfterLoad;

                void RestoreAfterLoad(object? sender, EventArgs args)
                {
                    scroll.Loaded -= RestoreAfterLoad;
                    RestoreScroll();
                }

                void RestoreScroll() => Dispatcher.Dispatch(async () =>
                {
                    if (ReferenceEquals(_scroll, scroll) && scroll.IsLoaded && !_tabTouchActive &&
                        Math.Abs(scroll.ScrollY - scrollOffset) > .5)
                        await scroll.ScrollToAsync(0, scrollOffset, animated: false);
                });
            }
        }
        SetOverlay(content.Overlay);
        _prepareOnIdle = content.PrepareOnIdle;
        UpdateFloatingFooter();
    }

    private View BackHeader(string? title, View? action, double titleInset = 0, string? subtitle = null)
    {
        var header = new Grid
        {
            ColumnDefinitions = [new(44), new(GridLength.Star), new(GridLength.Auto)],
            ColumnSpacing = 10,
            Padding = new Thickness(16, 8, 20, 4)
        };
        header.Add(_ui.BackButton("Back", _back!));
        if (title is not null)
        {
            var text = Ui.Label(title, 24, true);
            SemanticProperties.SetHeadingLevel(text, SemanticHeadingLevel.Level1);
            View heading = text;
            if (subtitle is not null)
            {
                var group = Ui.Stack(text, Ui.Label(subtitle, 14, muted: true));
                group.Spacing = -10;
                heading = group;
            }
            heading.Margin = new Thickness(titleInset, 0, 0, 0);
            heading.VerticalOptions = LayoutOptions.Center;
            header.Add(heading, 1);
        }
        if (action is not null)
            header.Add(action, 2);
        return header;
    }

    private void SetBody(View? body, bool scrollBehindHeader = false, bool scrollBehindFooter = false)
    {
        _prepareOnIdle = null;
        if (_filterSheet is not null)
        {
            if (_sheet == _filterSheet) DismissSheet(restoreFocus: false);
            Root.Remove(_filterSheet);
            _filterSheet = null;
        }
        if (_scroll is not null) _scroll.Scrolled -= OnScroll;
        if (_collection is not null)
        {
            _collection.Scrolled -= OnCollectionScroll;
            if (ReferenceEquals(_collection.Footer, _collectionClearance))
                _collection.Footer = null;
        }
        _collectionClearance = null;
        _scroll = body as ScrollView;
        SetScrollOverlap(scrollBehindHeader, scrollBehindFooter);
        _collection = body as CollectionView;
        var scrollable = _scroll is not null || _collection is not null;
        TopAccent.IsVisible = ShowsTopAccent && scrollable;
        _headerEdge.IsVisible = Header.IsVisible && scrollable;
        UpdateScrollOffset(_scroll?.ScrollY ?? 0);
        if (_scroll is not null)
        {
            _scroll.SafeAreaEdges = _usesNativeTabs ? SafeAreaEdges.Default : SafeAreaEdges.None;
            _scroll.Scrolled += OnScroll;
        }
        if (_collection is not null) _collection.Scrolled += OnCollectionScroll;
        Body.Content = body;
    }

    private void SetScrollOverlap(bool behindHeader, bool behindFooter)
    {
        if (_overlappedScrollContent is not null)
            _overlappedScrollContent.Padding = _scrollContentPadding;
        _overlappedScrollContent = behindHeader || behindFooter ? _scroll?.Content as Layout : null;
        _scrollContentPadding = _overlappedScrollContent?.Padding ?? default;
        _scrollBehindHeader = behindHeader && _overlappedScrollContent is not null;
        FooterFade.IsVisible = behindFooter && _overlappedScrollContent is not null;
        var row = _scrollBehindHeader ? 0 : 2;
        var rows = _scrollBehindHeader ? 3 : 1;
        Grid.SetRow(Body, row);
        Grid.SetRowSpan(Body, rows + (FooterFade.IsVisible ? 1 : 0));
        Grid.SetRow(_headerEdge, row);
        Grid.SetRowSpan(_headerEdge, rows);
        Header.ZIndex = _scrollBehindHeader ? 2 : 0;
        UpdateScrollOverlap();
    }

    private void UpdateScrollOverlap()
    {
        var headerHeight = _scrollBehindHeader ? Math.Max(0, Header.Height) : 0;
        _headerEdge.SetOverlappedHeaderHeight(headerHeight);
        var bottomInset = 0d;
        if (FooterFade.IsVisible)
        {
            var footerHeight = Math.Max(0, FixedActions.Height);
            FooterFade.HeightRequest = footerHeight + FooterFadeHeight;
            bottomInset = footerHeight + 18;
        }
        if (_overlappedScrollContent is not null)
        {
            var inset = _scrollContentPadding;
            _overlappedScrollContent.Padding = new Thickness(inset.Left, inset.Top + headerHeight, inset.Right, inset.Bottom + bottomInset);
        }
    }

    private void SetOverlay(View? overlay)
    {
        if (_overlay is not null) Screen.Remove(_overlay);
        _overlay = overlay;
        if (overlay is null)
            return;
        overlay.ZIndex = 5;
        // A list index is confined to the viewport below the header.
        if (Grid.GetRow(overlay) == 0) Grid.SetRowSpan(overlay, 4);
        Screen.Add(overlay);
        UpdateClearance();
    }

    private static void SetSlot(ContentView slot, View? value)
    {
        slot.Content = value;
        slot.IsVisible = value is not null;
    }

    private void UpdateSafeArea()
    {
#if ANDROID
        // The fitted window or the page's IME observer supplies keyboard clearance.
        Screen.SafeAreaEdges = SystemArea;
        BottomLayer.SafeAreaEdges = SystemArea;
#else
        // UIKit supplies the tab bar inset for the scrolling viewport.
        const SafeAreaRegions container = SafeAreaRegions.Container;
        Screen.SafeAreaEdges = _usesNativeTabs && !_restoreNativeTabs
            ? new SafeAreaEdges(container, container, container, SafeAreaRegions.SoftInput)
            : SafeAreaEdges.All;
#endif
    }

    partial void StartKeyboardAvoidance();
    partial void StopKeyboardAvoidance();

    private void UpdateFloatingFooter()
    {
        BottomLayer.IsVisible = !HasPanel && (FloatingActions.IsVisible || SessionStrip.IsVisible || TabHost.IsVisible);
        UpdateClearance();
    }

    private void UpdateClearance()
    {
        var clearance = FloatingFooter.Height > 0 && BottomLayer.IsVisible ? FloatingFooter.Height + 8 : 0;
        if (_scroll is not null)
        {
            var padding = _scroll.Padding;
            var bottom = Math.Max(24, clearance);
            if (Math.Abs(padding.Bottom - bottom) > .5)
                _scroll.Padding = new Thickness(padding.Left, padding.Top, padding.Right, bottom);
        }
        else if (_collection is not null)
        {
            var height = Math.Max(12, clearance);
            if (_overlay is not null && Grid.GetRow(_overlay) == 2)
                _overlay.Margin = new Thickness(0, 0, 0, height);
            if (_collectionClearance is null)
            {
                _collectionClearance = new BoxView { Color = Colors.Transparent, InputTransparent = true, HeightRequest = height };
                AutomationProperties.SetExcludedWithChildren(_collectionClearance, true);
                _collection.Footer = _collectionClearance;
            }
            else if (Math.Abs(_collectionClearance.HeightRequest - height) > .5)
                _collectionClearance.HeightRequest = height;
        }
    }

    private void UpdateScrollOffset(double offset)
    {
        if (TopAccent.IsVisible)
            TopAccent.Opacity = 1 - Math.Clamp(offset / TopAccentFadeDistance, 0, 1);
        _headerEdge.SetOffset(offset);
    }

    private void OnScroll(object? sender, ScrolledEventArgs args)
    {
        _lastScrollOrTouch = Stopwatch.GetTimestamp();
        UpdateScrollOffset(args.ScrollY);
    }

    private void OnCollectionScroll(object? sender, ItemsViewScrolledEventArgs args)
    {
        _lastScrollOrTouch = Stopwatch.GetTimestamp();
#if ANDROID
        if (sender is CollectionView { Handler.PlatformView: Android.Views.View list } && !list.CanScrollVertically(-1))
        {
            UpdateScrollOffset(0);
            return;
        }
#endif
        // Jumping through an index can move the adapter without a matching offset delta.
        UpdateScrollOffset(_overlay is not null && Grid.GetRow(_overlay) == 2 && args.FirstVisibleItemIndex > 1
            ? Math.Max(TopAccentFadeDistance, args.VerticalOffset) : args.VerticalOffset);
    }

    private void KeepFocusedInputVisible(object? sender, EventArgs args)
    {
        var height = Body.Height;
        var shrank = height > 0 && height < _previousViewportHeight - 1;
        _previousViewportHeight = height;
        if (!shrank || _scroll is not { Content: IVisualTreeElement content } scroll ||
            Descendants(content).OfType<InputView>().FirstOrDefault(input => input.IsFocused) is not { } entry)
            return;

        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), async () =>
        {
            if (!_appeared || _scroll != scroll || !entry.IsFocused || !entry.IsLoaded)
                return;
            var y = scroll.GetScrollPositionForElement(entry, ScrollToPosition.Start).Y;
            if (y < scroll.ScrollY + HeaderScrollEdge.FadeHeight || y + entry.Height > scroll.ScrollY + height)
                await scroll.ScrollToAsync(entry, ScrollToPosition.Center, animated: false);
        });
    }

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(BackgroundColor))
            _headerEdge?.Invalidate();
    }

    internal static ScrollView Scroll(View view) => new()
    {
        Content = view,
        Padding = new Thickness(20, 12, 20, 24),
        VerticalScrollBarVisibility = ScrollBarVisibility.Never
    };

    internal void ToggleMedia(bool playing)
    {
        if (Body.Content is IVisualTreeElement visual)
            foreach (var media in Descendants(visual).OfType<ExerciseMediaView>())
                media.SetPlaying(playing && !HasPanel);
    }

    private static IEnumerable<IVisualTreeElement> Descendants(IVisualTreeElement element)
    {
        yield return element;
        foreach (var child in element.GetVisualChildren())
            foreach (var descendant in Descendants(child))
                yield return descendant;
    }

    internal IEnumerable<View> TabSwipeExclusions()
    {
        if (_overlay is CatalogAlphabet { IsVisible: true } index)
            yield return index.TouchRail;
        if (FloatingFooter.IsVisible && BottomLayer.IsVisible)
            yield return FloatingFooter;
        foreach (var view in Descendants(Screen).OfType<View>())
            if (view.IsVisible && view is InputView or SearchBar or Picker or Slider or Stepper or
                CollectionView { ItemsLayout: LinearItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal } } or
                ScrollView { Orientation: ScrollOrientation.Horizontal or ScrollOrientation.Both })
                yield return view;
    }
}
