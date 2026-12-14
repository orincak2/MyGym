using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;
using MyGym.Application;
using MyGym.Core;
using Sharpnado.MaterialFrame;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private FeaturePage BuildTab(MainTab tab, TabReads reads, CancellationToken lifetime)
    {
        CalendarTab? calendar = null;
        Task<Visit[]> ReadVisits(CancellationToken ct) => reads.Visits.GetAsync(lifetime, ct);
        Task<PlanOverview> ReadPlans(CancellationToken ct) => reads.Plans.GetAsync(lifetime, ct);
        Task<InboxMessage[]> ReadInbox(CancellationToken ct) => reads.Inbox.GetAsync(lifetime, ct);

        var page = LayoutPage(_coachingMode && tab == MainTab.Home ? "Clients" : tab.ToString(), async ct =>
        {
            try
            {
                var access = await reads.Gym.GetAsync(lifetime, ct);
                ct.ThrowIfCancellationRequested();
                if (access?.Access != AccessStatus.Approved || _coachingMode && (access.Permissions & Permission.Coach) == 0)
                    throw new GymException(ErrorCode.Revoked, "GymAccessRequired");
                _gym = access;
                var showWorkout = tab switch
                {
                    MainTab.Training => false,
                    MainTab.Home => _coachingMode || _draftOwner is { } draftOwner && draftOwner != Session.Person.Id,
                    _ => true
                };
                var strip = SessionStripAsync(ct, showWorkout, ReadVisits);
                if (tab == MainTab.Training)
                {
                    var overview = ReadPlans(ct);
                    await Task.WhenAll(overview, strip);
                    ct.ThrowIfCancellationRequested();
                    return TrainingView(Session.Person.Id, await overview) with { Strip = await strip };
                }
                var content = BuildContentAsync(ct);
                await Task.WhenAll(content, strip);
                return (await content) with { Strip = await strip };
            }
            catch (GymException error) when (!ct.IsCancellationRequested &&
                error.Code is ErrorCode.Revoked or ErrorCode.Unauthorized)
            {
                ReopenTabContext();
                throw new OperationCanceledException(ct);
            }
        });
        page.ContentPresented += () => _ = OfferNearbyEntryAsync(page);
        return page;

        async Task<FeatureContent> BuildContentAsync(CancellationToken ct)
        {
            if (tab == MainTab.Catalog)
                return await CatalogLandingAsync(ct);
            if (tab == MainTab.Calendar)
            {
                calendar ??= CreateCalendarTab(ReadVisits, lifetime);
                await calendar.Refresh(ct);
                return new FeatureContent(calendar.Body);
            }
            if (tab == MainTab.Home && !_coachingMode)
            {
                var home = HomeViewAsync(ReadVisits, ReadPlans, ct);
                var unread = HomeUnreadAsync(ct);
                await Task.WhenAll(home, unread);
                var header = GymHeader(await unread);
                header.Margin = new Thickness(20, 12, 20, 4);
                return new FeatureContent(FeaturePage.Scroll(await home), Header: header,
                    ReuseScrollView: true, ScrollBehindHeader: true);
            }
            var body = tab switch
            {
                MainTab.Home => await ClientsViewAsync(ct),
                _ => await ProfileViewAsync(ReadInbox, ct)
            };
            return new FeatureContent(FeaturePage.Scroll(Ui.Stack(body)), ReuseScrollView: true);
        }

        async Task<int> HomeUnreadAsync(CancellationToken ct)
        {
            try { return (await ReadInbox(ct)).Count(message => !message.Read); }
            catch (GymException error) when (error.Code is ErrorCode.Unavailable or ErrorCode.NotConfigured) { return 0; }
        }
    }

    private View GymHeader(int unreadCount)
    {
        var gym = Gym;
        var header = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(44)],
            Padding = new Thickness(0, 0, 2, 0),
            MinimumHeightRequest = 72
        };
        var identity = new Grid { ColumnDefinitions = [new(58), new(GridLength.Star)], ColumnSpacing = 6 };
        var logo = Ui.GymLogo(gym.IconKey, 58);
        identity.Add(logo);
        var title = Ui.Label(gym.Name, 19, true);
        var labels = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center, Children = { title } };
        identity.Add(labels, 1);
        identity.Padding = new Thickness(6, 8, 4, 6);
        var hours = GymHoursLabel();
#if ANDROID
        title.HandlerChanged += CompactGymHeaderLabel;
#endif
        var chevron = Ui.Icon("Down", 13, "Muted");
        chevron.Margin = new Thickness(6, 1, 0, 0);
        var hoursRow = new FlexLayout
        {
            AlignItems = FlexAlignItems.Start, MinimumHeightRequest = 28, Children = { hours, chevron }
        };
        FlexLayout.SetShrink(hours, 1);
        FlexLayout.SetShrink(chevron, 0);
        labels.Padding = new Thickness(0, 5, 0, 0);
        labels.Add(hoursRow);
        header.Add(UI.Tap(identity, gym.Name, () => ShowGymSheetAsync(identity)));
        SemanticProperties.SetHint(identity, Texts.Get("GymDetail"));
        header.Add(GymNotificationsButton(unreadCount), 1);

        DateOnly? displayedDay = null;
        var timer = header.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMinutes(1);
        timer.Tick += (_, _) => RefreshHours();
        header.Loaded += (_, _) => { RefreshHours(); timer.Start(); };
        header.Unloaded += (_, _) => timer.Stop();
        RefreshHours();
        return header;

        void RefreshHours()
        {
            var today = Rules.LocalDate(Now, gym.TimeZoneId);
            if (displayedDay == today) return;
            displayedDay = today;
            hours.Text = TodayHoursCaption(gym, today);
            SemanticProperties.SetDescription(identity, $"{gym.Name}, {hours.Text}");
        }
    }

    private View GymNotificationsButton(int unreadCount)
    {
        var description = unreadCount > 0 ? $"{Texts.Get("Notifications")} ({unreadCount})" : "Notifications";
        var button = UI.GlassIconButton("Bell", description, () => PushAsync(InboxPage()), size: 19);
        button.Margin = new Thickness(0, 8, 0, 6);
        if (unreadCount == 0) return button;

        var count = Ui.Label(unreadCount > 99 ? "99+" : unreadCount.ToString(Texts.Slovak), 10, true);
        count.SetDynamicResource(Label.TextColorProperty, "OnAccent");
        count.HorizontalTextAlignment = TextAlignment.Center;
        count.VerticalTextAlignment = TextAlignment.Center;
        var badge = new Border
        {
            Content = count, WidthRequest = unreadCount > 9 ? 25 : 18, HeightRequest = 18,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End,
            TranslationY = -17, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 }
        };
        badge.SetDynamicResource(VisualElement.BackgroundColorProperty, "Accent");
        Ui.Decoration(badge);
        return new Grid { Children = { button, badge } };
    }

    private static Label GymHoursLabel()
    {
        var hours = Ui.Label("", 13, muted: true);
        hours.MaxLines = 1;
        hours.LineBreakMode = LineBreakMode.TailTruncation;
#if ANDROID
        hours.HandlerChanged += CompactGymHeaderLabel;
#endif
        return hours;
    }

#if ANDROID
    private static void CompactGymHeaderLabel(object? sender, EventArgs args)
    {
        if (sender is Label { Handler.PlatformView: Android.Widget.TextView text })
            text.SetIncludeFontPadding(false);
    }
#endif

    private static string ShortDayName(DayOfWeek day) =>
        Texts.Slovak.TextInfo.ToTitleCase(Texts.Slovak.DateTimeFormat.GetAbbreviatedDayName(day));

    private static string TodayHoursCaption(Gym gym, DateOnly day) =>
        $"{ShortDayName(day.DayOfWeek)} {OpeningHoursCaption(Rules.OpeningHoursOn(gym, day))}";

    private static string OpeningHoursCaption(GymOpeningInterval[]? hours) => hours switch
    {
        null => Texts.Get("GymHoursUnavailable"),
        [] => Texts.Get("GymClosedToday"),
        [{ StartMinute: 0, EndMinute: 1440 }] => Texts.Get("GymOpenAllDay"),
        _ => string.Join(", ", hours.Select(interval => $"{GymHour(interval.StartMinute)} - {GymHour(interval.EndMinute)}"))
    };

    private static string GymHour(int minute) => $"{minute / 60:D2}:{minute % 60:D2}";

    private async Task<View?> SessionStripAsync(CancellationToken ct, bool showWorkout,
        Func<CancellationToken, Task<Visit[]>>? readVisits = null)
    {
        WorkoutDraft? draft = null;
        var owner = _draftOwner ?? Session.Person.Id;
        if (showWorkout)
        {
            try { draft = await runtime.ResumeAsync(owner, ct); }
            catch (GymException failure) when (failure.Code == ErrorCode.Revoked) { _draftOwner = null; }
        }
        if (draft is not null)
            return Ui.Card(UI.MenuRow(draft.Finish?.Submitted == true ? "CheckSave" : "ResumeWorkout", "Training", () => OpenWorkoutAsync(draft)), 8);
        var history = await (readVisits is null ? visits.GetVisitsAsync(Gym.Id, ct) : readVisits(ct));
        var active = history.FirstOrDefault(v => v.ClosedAt is null);
        if (active is null)
            return null;

        var time = VisitTimeLabel(active, 16);
        var leave = Ui.Label("LeaveGym", 15, true);
        leave.SetDynamicResource(Label.TextColorProperty, "Accent");
        leave.VerticalOptions = LayoutOptions.Center;
        var action = new HorizontalStackLayout
        {
            VerticalOptions = LayoutOptions.Center, Spacing = 6,
            Children = { Ui.Icon("Logout", 20, "Accent"), leave }
        };
        var row = new Grid
        {
            ColumnDefinitions = [new(24), new(GridLength.Star), new(GridLength.Auto)],
            ColumnSpacing = 10, Padding = new Thickness(14, 8), MinimumHeightRequest = 52
        };
        row.Add(Ui.Icon("Clock", 23));
        row.Add(time, 1);
        row.Add(action, 2);

        var useBlur = !OperatingSystem.IsAndroid() || OperatingSystem.IsAndroidVersionAtLeast(31);
        var tint = new BoxView { Opacity = useBlur ? .84 : .88 };
        tint.SetDynamicResource(BoxView.ColorProperty, "Surface");
        View backdrop = tint;
        if (useBlur)
        {
            var glass = new MaterialFrame
            {
                Content = tint, MaterialTheme = MaterialFrame.Theme.AcrylicBlur,
                Padding = 0, CornerRadius = 0, AndroidBlurRadius = 12,
                AndroidBlurOverlayColor = Colors.Transparent
            };
            glass.SetAppTheme(MaterialFrame.MaterialBlurStyleProperty, MaterialFrame.BlurStyle.Light, MaterialFrame.BlurStyle.Dark);
#if ANDROID
            glass.SetBinding(MaterialFrame.AndroidBlurRootElementProperty, static (FeaturePage page) => page.BackdropRoot,
                source: new RelativeBindingSource(RelativeBindingSourceMode.FindAncestor, typeof(FeaturePage)));
#endif
            backdrop = glass;
        }
        Ui.Decoration(backdrop);
        var layers = new Grid { Children = { backdrop, row } };
        var strip = Ui.Panel(layers, 0, new CornerRadius(26));
        strip.RemoveDynamicResource(VisualElement.BackgroundProperty);
        strip.Background = Brush.Transparent;
        UI.Tap(row, "LeaveGym", () => ShowEntrySheetAsync(row, exitVisitId: active.Id), strip);
        row.SetBinding(SemanticProperties.HintProperty, static (Label label) => label.Text, source: time);
        return strip;
    }

    private Label VisitTimeLabel(Visit visit, double size)
    {
        var label = Ui.Label("", size, true);
        label.VerticalOptions = LayoutOptions.Center;
        var format = Texts.Get("VisitDuration");
        var timer = label.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(15);
        timer.Tick += (_, _) => UpdateTime();
        label.Loaded += (_, _) => { UpdateTime(); timer.Start(); };
        label.Unloaded += (_, _) => timer.Stop();
        UpdateTime();
        return label;

        void UpdateTime() => label.Text = string.Format(Texts.Slovak, format,
            Math.Max(0, (int)(clock.GetUtcNow() - visit.EnteredAt).TotalMinutes));
    }

    private async Task<View> HomeViewAsync(Func<CancellationToken, Task<Visit[]>> readVisits,
        Func<CancellationToken, Task<PlanOverview>> readPlans, CancellationToken ct)
    {
        var gym = Gym;
        var entitlementsRequest = memberships.GetMembershipsAsync(gym.Id, ct);
        var partnerOffersRequest = memberships.GetEntryPartnersAsync(gym.Id, ct);
        var visitsRequest = readVisits(ct);
        var reservationsRequest = bookings.GetBookingsAsync(ct);
        var workoutRequest = HomeWorkoutCardAsync(gym.Id, readPlans, ct);
        await Task.WhenAll(entitlementsRequest, partnerOffersRequest, visitsRequest, reservationsRequest, workoutRequest);
        ct.ThrowIfCancellationRequested();
        var entitlements = await entitlementsRequest;
        var partnerOffers = await partnerOffersRequest;
        var visitsInGym = await visitsRequest;
        var reservations = await reservationsRequest;
        var now = Now;
        var active = entitlements.FirstOrDefault(item => item.IsUsable(now));
        var isInGym = visitsInGym.Any(visit => visit.ClosedAt is null);
        var stack = Ui.Stack();
        if (gym.Announcement is { } announcement && !string.IsNullOrWhiteSpace(announcement.Title))
            stack.Add(HomeAnnouncement(announcement));
        var passTitle = new HorizontalStackLayout { Spacing = 10,
            Children = { Ui.Icon("Ticket", 23), Ui.Label("Membership", 21, true) } };
        var membership = Ui.Stack(passTitle);
        membership.Spacing = 6;
        if (active is not null)
            membership.Add(HomeMembershipDetail(active, gym.TimeZoneId));
        else
            membership.Add(Ui.Label(MembershipAvailability(entitlements, partnerOffers, now), muted: true));
        if (active is not null || partnerOffers.Length > 0 || isInGym)
        {
            Button? qr = null;
            qr = UI.Button(active is null && partnerOffers.Length > 0 ? "EntryOptions" : "ShowQr", () => ShowEntrySheetAsync(qr), true);
            qr.Margin = new Thickness(0, 9, 0, 0);
            qr.ImageSource = "ic_qr.png";
            qr.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 9);
            membership.Add(qr);
        }
        var workout = await workoutRequest;
        var pass = Ui.Card(membership, 17, outlined: false);
        stack.Add(isInGym ? workout : pass);
        stack.Add(isInGym ? pass : workout);

        var next = reservations.Where(b => b.Slot.GymId == gym.Id && b.Slot.Start > Now &&
            b.Status is BookingStatus.Confirmed or BookingStatus.PendingApproval).MinBy(b => b.Slot.Start);
        if (next is not null)
            stack.Add(ReservationCard(next));
        else
            stack.Add(Ui.Card(UI.MenuRow("Reserve", "Calendar", () => SelectTabAsync(MainTab.Calendar)), outlined: false));
        stack.Add(HomeVisitsCard(gym, visitsInGym));
        return stack;
    }

    private View ReservationCard(Booking next)
    {
        var title = new HorizontalStackLayout { Spacing = 12 };
        title.Add(Ui.Icon("Calendar", 28)); title.Add(Ui.Label("NextBooking", 18, true));
        var content = Ui.Stack(title, Ui.Label(next.Slot.Name, 26, true));
        var line = new Grid { ColumnDefinitions = [new(GridLength.Star), new(30)] };
        line.Add(Ui.Label(LocalTime(next.Slot.Start, Gym.TimeZoneId).ToString("ddd d. M. HH:mm", Texts.Slovak), 17, muted: true));
        line.Add(Ui.Icon("Next", 18, "Accent"), 1); content.Add(line);
        return UI.Tap(Ui.Card(content, 20, outlined: false), next.Slot.Name, () => PushAsync(SlotPage(next.Slot.Id)));
    }

    private FeaturePage GymDetailPage(Guid gymId) => Page("GymDetail", async ct =>
    {
        var gym = (await gyms.SearchGymsAsync("", ct)).Single(g => g.Id == gymId);
        return Ui.Stack(Ui.Label(gym.Name, 30, true), Ui.Card(Ui.Stack(Ui.Label(gym.Address),
            Ui.Label(gym.TimeZoneId, muted: true))),
            UI.Button(gym.Favorite ? "RemoveFavorite" : "AddFavorite", async () =>
            {
                await gyms.SetGymFavoriteAsync(gymId, !gym.Favorite); await BackAsync();
            }));
    });

    private static View GymSheetTitle(Gym gym, View? status = null, bool compact = false)
    {
        var logoWidth = compact ? 38 : status is null ? 58 : 50;
        var logoSize = compact ? 38 : status is null ? 42 : 48;
        var header = new Grid { ColumnDefinitions = [new(logoWidth), new(GridLength.Star)],
            ColumnSpacing = compact || status is not null ? 8 : 12 };
        var logo = Ui.GymLogo(gym.IconKey, logoSize);
        Ui.Decoration(logo);
        header.Add(logo);
        var name = Ui.Label(gym.Name, compact ? 19 : 22, true);
        name.VerticalOptions = LayoutOptions.Center;
#if ANDROID
        if (status is not null)
            name.HandlerChanged += CompactGymHeaderLabel;
#endif
        SemanticProperties.SetHeadingLevel(name, SemanticHeadingLevel.Level1);
        header.Add(status is null ? name : new VerticalStackLayout
        {
            Spacing = 1, VerticalOptions = LayoutOptions.Center, Children = { name, status }
        }, 1);
        return header;
    }

    private async Task ShowEntrySheetAsync(View? opener = null, bool firstVisitOnly = false,
        Guid? exitVisitId = null, CancellationToken ct = default)
    {
        if (Foreground() is not FeaturePage { HasPanel: false } host) return;
        var gym = Gym;
        var entitlements = await memberships.GetMembershipsAsync(gym.Id, ct);
        var history = await visits.GetVisitsAsync(gym.Id, ct);
        if (Foreground() != host || ct.IsCancellationRequested || host.HasPanel ||
            (firstVisitOnly && !EntryProximity.MayOffer(gym, history, Now))) return;
        var activeVisit = history.FirstOrDefault(v => v.ClosedAt is null);
        if (exitVisitId.HasValue && activeVisit?.Id != exitVisitId)
        {
            await host.ReloadAsync();
            return;
        }
        if (activeVisit is not null)
        {
            VisitExitPass exitPass;
            try { exitPass = await visits.IssueExitPassAsync(activeVisit.Id, ct); }
            catch (GymException error) when (error.Code == ErrorCode.Conflict && error.MessageKey == "VisitAlreadyClosed")
            {
                if (Foreground() == host && !host.HasPanel)
                    await host.ReloadAsync();
                return;
            }
            if (Foreground() != host || ct.IsCancellationRequested || host.HasPanel) return;
            var entitlement = entitlements.FirstOrDefault(e => e.Id == activeVisit.EntitlementId);
            var title = activeVisit.Partner?.ToString() ?? entitlement?.Name ?? Texts.Get("ActiveVisit");
            var exitBody = Ui.Stack(CenterLabel(title, 22, bold: true));
            if (entitlement is not null)
                exitBody.Add(CenterLabel(MembershipDetail(entitlement, gym.TimeZoneId), 16, muted: true));
            exitBody.Add(EntryQrView(exitPass.Payload));
            var time = VisitTimeLabel(activeVisit, 19);
            time.HorizontalTextAlignment = TextAlignment.Center;
            exitBody.Add(time);
            host.ShowSheet(GymSheetTitle(gym), exitBody, UI.Button("EndVisit", async () =>
            {
                await visits.EndVisitAsync(activeVisit.Id);
                host.DismissSheet(restoreFocus: false);
                await host.ReloadAsync();
            }, true), opener);
            return;
        }

        var partnerOffers = await memberships.GetEntryPartnersAsync(gym.Id, ct);
        if (Foreground() != host || ct.IsCancellationRequested || host.HasPanel) return;
        var now = Now;
        var choices = entitlements.Where(e => e.IsUsable(now)).Select(e => new EntryChoice(e.Name, e, null))
            .Concat(partnerOffers.Select(offer => new EntryChoice(offer.Partner.ToString(), null, offer))).ToArray();
        if (choices.Length == 0)
        {
            if (!firstVisitOnly)
                await UI.NoticeAsync("Membership", MembershipAvailability(entitlements, partnerOffers, now));
            return;
        }

        var content = new VerticalStackLayout { Spacing = 2 };
        var choice = Ui.Picker("EntryOptions", choices, item => item.Name);
        if (choices.Length > 1)
        {
            choice.FontSize = 17;
            choice.MinimumHeightRequest = 44;
            choice.HorizontalTextAlignment = TextAlignment.Center;
            choice.SetDynamicResource(Picker.FontFamilyProperty, "FontStrong");
            var dropdown = new Grid
            {
                ColumnDefinitions = [new(GridLength.Auto), new(22)], HorizontalOptions = LayoutOptions.Center
            };
            dropdown.Add(choice);
            var chevron = new Grid { Children = { Ui.Icon("Down", 12) } };
            chevron.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => choice.Focus()) });
            AutomationProperties.SetExcludedWithChildren(chevron, true);
            dropdown.Add(chevron, 1);
            content.Add(dropdown);
        }
        else
            content.Add(CenterLabel(choices[0].Name, 17, bold: true));
        var qrHost = new ContentView(); content.Add(qrHost);
        var footer = new ContentView();
        var simulation = EntrySimulation;
        var render = 0;
        async Task RenderAsync()
        {
            var generation = ++render;
            footer.Content = null;
            qrHost.Content = null;
            var selected = choices[Math.Max(0, choice.SelectedIndex)];
            if (selected.Partner is { } offer)
            {
                var instructions = offer.Partner == EntryPartner.UpBalansea ? "UpBalanseaInstructions" : offer.Formats switch
                {
                    PartnerProofFormat.OfficialApp => "MultiSportAppInstructions",
                    PartnerProofFormat.PhysicalCard => "MultiSportCardInstructions",
                    _ => "MultiSportInstructions"
                };
                var advisory = CenterLabel(Texts.Get(instructions), 15, muted: true);
                advisory.Margin = new Thickness(0, 4, 0, 10);
                qrHost.Content = advisory;
                if (simulation is not null && (offer.Formats & PartnerProofFormat.OfficialApp) != 0)
                {
                    var area = Enum.GetValues<EntryArea>().First(value => MembershipRules.Covers(offer.Areas, value));
                    var request = new PartnerDemoEntry(Guid.NewGuid(), offer.Partner, area);
                    footer.Content = UI.TextButton("ReaderDemo", () => OpenEntryReaderAsync(host,
                        () => simulation.SimulatePartnerEntryAsync(gym.Id, request)));
                }
                return;
            }

            var membership = selected.Membership!;
            var pass = await visits.IssueEntryPassAsync(gym.Id, membership.Id);
            if (generation != render || Foreground() != host) return;
            var membershipBody = new VerticalStackLayout { Spacing = 12 };
            membershipBody.Add(CenterLabel(MembershipExpiry(membership, gym.TimeZoneId), 14, muted: true));
            membershipBody.Add(EntryQrView(pass.Payload, compact: true));
            if (membership.Remaining is { } count)
                membershipBody.Add(CenterLabel(MembershipBalance(count), 14, bold: true));
            qrHost.Content = membershipBody;
            if (simulation is not null)
            {
                var operation = Guid.NewGuid();
                footer.Content = UI.TextButton("ReaderDemo", () => OpenEntryReaderAsync(host,
                    () => simulation.ConfirmEntryAsync(pass.Id, operation)));
            }
        }
        choice.SelectedIndexChanged += async (_, _) => await UI.GuardAsync(RenderAsync);
        await RenderAsync();
        if (Foreground() == host && !ct.IsCancellationRequested)
            host.ShowSheet(GymSheetTitle(gym, compact: true), content, simulation is not null ? footer : null, opener,
                style: SheetStyle.Compact);
    }

    private Task OpenEntryReaderAsync(FeaturePage host, Func<Task<Visit>> confirm)
    {
        host.DismissSheet(restoreFocus: false);
        return PushAsync(ReaderPage(confirm));
    }

    private static View EntryQrView(string payload, bool compact = false)
    {
        var qr = new GraphicsView { Drawable = new QrDrawable(EntryQr.Encode(payload)), BackgroundColor = Colors.White };
        SemanticProperties.SetDescription(qr, Texts.Get("QrDescription"));
        if (!compact)
        {
            qr.HeightRequest = 280;
            return qr;
        }

        const double maximumSide = 256;
        var paper = new Border
        {
            Content = qr, WidthRequest = maximumSide, HeightRequest = maximumSide,
            HorizontalOptions = LayoutOptions.Center, StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 18 }
        };
        var frame = new Grid { Children = { paper } };
        frame.SizeChanged += (_, _) =>
        {
            var side = Math.Min(frame.Width, maximumSide);
            if (side <= 0 || Math.Abs(side - paper.WidthRequest) < .5) return;
            paper.WidthRequest = side;
            paper.HeightRequest = side;
        };
        return frame;
    }

    private FeaturePage ReaderPage(Func<Task<Visit>> confirm) => StaticPage("ReaderDemo", () =>
        Ui.Stack(Ui.Label("ReaderDemo", 28, true), Ui.Label("ReaderDemoText"),
            UI.Button("ConfirmEntry", async () =>
            {
                var visit = await confirm();
                await PushAsync(VisitPage(visit.Id));
            }, true)));

    private FeaturePage VisitPage(Guid visitId)
    {
        FeaturePage? page = null;
        page = Page("VisitDetail", async ct =>
        {
            var visit = (await visits.GetVisitsAsync(Gym.Id, ct)).FirstOrDefault(v => v.Id == visitId)
                ?? throw new GymException(ErrorCode.NotFound, "VisitNotFound");
            var stack = Ui.Stack(Ui.Label(visit.GymName, 27, true), Ui.Card(Ui.Stack(Ui.Label(VisitLabel(visit)),
                Ui.Label(visit.Source.ToString(), muted: true))));
            if (visit.ClosedAt is null)
                stack.Add(UI.Button("EndVisit", async () =>
                {
                    await visits.EndVisitAsync(visit.Id);
                    await page!.ReloadAsync();
                }, true));
            return stack;
        });
        return page;
    }

    private sealed record CalendarTab(View Body, Func<CancellationToken, Task> Refresh);

    private CalendarTab CreateCalendarTab(Func<CancellationToken, Task<Visit[]>> readVisits, CancellationToken lifetime)
    {
        var date = Rules.LocalDate(Now, Gym.TimeZoneId);
        var reserve = false;
        var week = true;
        var category = "";
        var host = FeaturePage.Scroll(Ui.Stack());
        var renderGeneration = 0;
        return new CalendarTab(host, RenderAsync);

        async Task RenderAsync(CancellationToken ct = default)
        {
            if (lifetime.IsCancellationRequested)
                return;
            if (!ct.CanBeCanceled)
                ct = lifetime;
            var generation = ++renderGeneration;
            var gym = Gym;
            var start = reserve && week ? date.AddDays(-((7 + (int)date.DayOfWeek - (int)DayOfWeek.Monday) % 7)) :
                new DateOnly(date.Year, date.Month, 1);
            var stop = reserve && week ? start.AddDays(7) : start.AddMonths(1);
            var schedule = reserve ? await bookings.GetSlotsAsync(gym.Id, InGym(start, gym.TimeZoneId),
                InGym(stop, gym.TimeZoneId), ct) : [];
            var entries = reserve ? [] : await readVisits(ct);
            if (generation != renderGeneration || gym.Id != _gym?.Id || ct.IsCancellationRequested)
                return;

            var stack = Ui.Stack(Ui.Label("Calendar", 29, true),
                UI.Segments(UI.Button("Visits", async () => { reserve = false; await RenderAsync(); }, !reserve),
                    UI.Button("Bookings", async () => { reserve = true; await RenderAsync(); }, reserve)));
            if (reserve)
                stack.Add(Ui.Row(UI.TextButton("MyBookings", () => PushAsync(MyBookingsPage())),
                    UI.Button(week ? "Month" : "Week", async () => { week = !week; await RenderAsync(); })));
            var title = reserve && week ? $"{start:d.M.} – {stop.AddDays(-1):d.M.}" : start.ToString("MMMM yyyy", Texts.Slovak);
            var month = new Grid { ColumnDefinitions = [new(44), new(GridLength.Star), new(44)] };
            month.Add(UI.IconButton("Back", "Predchádzajúci", () => ShiftAsync(-1), true));
            var monthLabel = Ui.Label(title, 17, true); monthLabel.HorizontalTextAlignment = TextAlignment.Center; monthLabel.VerticalOptions = LayoutOptions.Center;
            month.Add(monthLabel, 1); month.Add(UI.IconButton("Next", "Nasledujúci", () => ShiftAsync(1), true), 2);
            var calendar = Ui.Stack(month); calendar.Spacing = 5;
            var first = reserve && week ? start : start.AddDays(-((7 + (int)start.DayOfWeek - (int)DayOfWeek.Monday) % 7));
            if (!reserve || !week)
                calendar.Add(Ui.Row(new[] { "Po", "Ut", "St", "Št", "Pi", "So", "Ne" }
                    .Select(s => (View)Ui.Label(s, 12, muted: true)).ToArray()));
            var count = reserve && week ? 7 : 42;
            for (var i = 0; i < count; i += 7)
            {
                var days = new List<View>(7);
                for (var j = 0; j < 7; j++)
                {
                    var selectedDay = first.AddDays(i + j);
                    var marked = reserve ? schedule.Any(slot => LocalDate(slot.Start, gym.TimeZoneId) == selectedDay &&
                        !slot.Cancelled && (category.Length == 0 || slot.Name == category)) :
                        entries.Any(v => LocalDate(v.EnteredAt, gym.TimeZoneId) == selectedDay);
                    var button = UI.TextButton($"{selectedDay.Day}\n{(marked ? "•" : " ")}",
                        async () => { date = selectedDay; await RenderAsync(); });
                    button.FontSize = 14; button.MinimumHeightRequest = 36;
                    if (selectedDay.Month != date.Month) button.Opacity = .4;
                    if (selectedDay == date)
                    {
                        button.SetDynamicResource(Button.BorderColorProperty, "Accent");
                        button.RemoveDynamicResource(Button.CornerRadiusProperty);
                        button.BorderWidth = 2;
                        button.CornerRadius = 18;
                    }
                    if (reserve && marked) button.SetDynamicResource(VisualElement.BackgroundColorProperty, "Selection");
                    button.Padding = 0;
                    button.MinimumWidthRequest = 0;
                    SemanticProperties.SetDescription(button, selectedDay.ToString("D", Texts.Slovak));
                    days.Add(button);
                }
                calendar.Add(Ui.Row([.. days]));
            }
            stack.Add(Ui.Card(calendar, 7));
            if (reserve)
            {
                var filters = new HorizontalStackLayout { Spacing = 8 };
                foreach (var name in new[] { "" }.Concat(schedule.Select(slot => slot.Name).Distinct()))
                    filters.Add(UI.Button(name.Length == 0 ? "All" : name, async () => { category = name; await RenderAsync(); }, name == category));
                stack.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = filters });
            }
            stack.Add(Ui.Label(date.ToString("dddd, d. MMMM", Texts.Slovak), 18, true));
            var rendered = 0;
            if (reserve)
            {
                foreach (var slot in schedule.Where(s => LocalDate(s.Start, gym.TimeZoneId) == date &&
                    (category.Length == 0 || s.Name == category)))
                {
                    var row = new Grid { ColumnDefinitions = [new(60), new(1), new(GridLength.Star)], ColumnSpacing = 14 };
                    row.Add(Ui.Label(LocalTime(slot.Start, gym.TimeZoneId).ToString("HH:mm"), 18, true)); row.Add(Ui.Divider(true), 1);
                    row.Add(Ui.Stack(Ui.Label(slot.Name, 18, true), Ui.Label(CapacityLabel(slot), 14)), 2);
                    stack.Add(UI.Tap(Ui.Card(row), slot.Name, () => PushAsync(SlotPage(slot.Id))));
                    rendered++;
                }
            }
            else
            {
                foreach (var visit in entries.Where(v => LocalDate(v.EnteredAt, gym.TimeZoneId) == date))
                {
                    stack.Add(Ui.Card(UI.Button(VisitLabel(visit), () => PushAsync(VisitPage(visit.Id)))));
                    rendered++;
                }
            }
            if (rendered == 0) stack.Add(Ui.Label(reserve ? "NoSlots" : "NoVisits", muted: true));
            host.Content = stack;
        }

        Task ShiftAsync(int amount)
        {
            date = reserve && week ? date.AddDays(amount * 7) : date.AddMonths(amount);
            return RenderAsync();
        }
    }

    private FeaturePage SlotPage(Guid slotId)
    {
        FeaturePage? page = null;
        BookingRequest? pending = null;
        page = LayoutPage("BookingDetail", async ct =>
        {
            var slot = await bookings.GetSlotAsync(slotId, ct);
            var gym = (await gyms.SearchGymsAsync("", ct)).Single(g => g.Id == slot.GymId);
            var existing = (await bookings.GetBookingsAsync(ct)).FirstOrDefault(b => b.Slot.Id == slotId &&
                b.Status is BookingStatus.Confirmed or BookingStatus.PendingApproval);
            var stack = Ui.Stack(Ui.Label(existing is null ? CapacityLabel(slot) : existing.Status.ToString(), 22, true));
            Button? action = null;
            var details = Ui.Stack(DetailRow("Calendar", LocalTime(slot.Start, gym.TimeZoneId).ToString("dddd, d. MMMM", Texts.Slovak),
                $"{LocalTime(slot.Start, gym.TimeZoneId):HH:mm} – {LocalTime(slot.End, gym.TimeZoneId):HH:mm}"), Ui.Divider(),
                DetailRow("Home", gym.Name, gym.Address));
            if (slot.TrainerName is { } trainer) { details.Add(Ui.Divider()); details.Add(DetailRow("Profile", trainer)); }
            stack.Add(Ui.Card(details));
            var deadline = Ui.Label($"{Texts.Get("CancellationDeadline")} {LocalTime(slot.Deadline, gym.TimeZoneId):d.M. HH:mm}", 15, muted: true);
            deadline.Margin = new Thickness(0, 28); stack.Add(deadline);
            if (existing is not null)
            {
                if (Now < slot.Start)
                    action = UI.OutlineButton("CancelBooking", () => CancelBookingAsync(existing, page!));
            }
            else if (Now < slot.Start && !slot.Cancelled)
            {
                var full = slot.Held >= slot.Capacity;
                if (!full || slot.Kind == SlotKind.Group && slot.TrainerId.HasValue)
                    action = UI.Button(full ? "AskCoach" : "Reserve", async () =>
                    {
                        var request = pending ??= new(Guid.NewGuid(), slot.Id, slot.Version,
                            full ? RequestKind.OverCapacity : RequestKind.Normal);
                        try
                        {
                            await bookings.BookAsync(request);
                            pending = null;
                            await page!.ReloadAsync();
                        }
                        catch (GymException error) when (error.Code is ErrorCode.CapacityChanged or ErrorCode.Conflict)
                        {
                            pending = null;
                            await page!.ReloadAsync();
                            throw;
                        }
                    }, true);
            }

            var granted = Rules.CanManage(gym.Permissions, Permission.ScheduleManage | Permission.AttendanceManage);
            var ownSlot = slot.TrainerId == Session.Person.Id && (gym.Permissions & Permission.Coach) != 0;
            if (granted || ownSlot)
                stack.Add(UI.Button("ManageSlot", () => PushAsync(SlotAdminPage(slot.Id))));
            return new FeatureContent(FeaturePage.Scroll(stack), Footer: action, Title: slot.Name);
        }, tabs: true);
        return page;
    }

    private static View DetailRow(string icon, string title, string? subtitle = null)
    {
        var row = new Grid { ColumnDefinitions = [new(35), new(GridLength.Star)], ColumnSpacing = 16, MinimumHeightRequest = 50 };
        row.Add(Ui.Icon(icon, 27));
        var text = Ui.Stack(Ui.Label(title, 18, true)); text.Spacing = 4;
        if (!string.IsNullOrWhiteSpace(subtitle)) text.Add(Ui.Label(subtitle, 15));
        row.Add(text, 1); return row;
    }

    private FeaturePage MyBookingsPage()
    {
        FeaturePage? page = null;
        var upcoming = true;
        page = Page("MyBookings", async ct =>
        {
            var reservations = await bookings.GetBookingsAsync(ct);
            var list = reservations.Where(b => upcoming ==
                (b.Slot.Start > Now && b.Status is BookingStatus.Confirmed or BookingStatus.PendingApproval)).ToArray();
            var gymsById = (await gyms.SearchGymsAsync("", ct)).ToDictionary(gym => gym.Id);
            var stack = Ui.Stack(Ui.Label("MyBookings", 29, true), UI.Segments(
                UI.Button("Upcoming", async () => { upcoming = true; await page!.ReloadAsync(); }, upcoming),
                UI.Button("Past", async () => { upcoming = false; await page!.ReloadAsync(); }, !upcoming)));
            foreach (var booking in list)
            {
                var gym = gymsById[booking.Slot.GymId];
                stack.Add(Ui.Card(Ui.Stack(Ui.Label(booking.Slot.Name, 19, true),
                    Ui.Label($"{gym.Name} · {LocalTime(booking.Slot.Start, gym.TimeZoneId):d.M. HH:mm}"),
                    Ui.Label(booking.Status.ToString(), muted: true),
                    UI.Button("BookingDetail", () => PushAsync(SlotPage(booking.Slot.Id))))));
            }
            if (list.Length == 0) stack.Add(Ui.Label("NoBookings"));
            return stack;
        }, tabs: true);
        return page;
    }

    private async Task CancelBookingAsync(Booking booking, FeaturePage page)
    {
        if (!await UI.ConfirmAsync("CancelBooking", Now > booking.Slot.Deadline ? "LateCancelWarning" : "CancelBookingQuestion"))
            return;
        await bookings.CancelBookingAsync(booking.Id, booking.Version);
        await page.ReloadAsync();
    }

    private sealed record EntryChoice(string Name, Entitlement? Membership, EntryPartnerOffer? Partner);

    private static Label CenterLabel(string text, double size, bool bold = false, bool muted = false)
    {
        var label = Ui.Label("", size, bold, muted);
        label.Text = text;
        label.HorizontalTextAlignment = TextAlignment.Center;
        return label;
    }

    private static Label HomeMembershipDetail(Entitlement membership, string zone)
    {
        if (membership.Remaining is not { } count)
            return Ui.Label(MembershipExpiry(membership, zone), 15, muted: true);
        var parts = MembershipBalanceFormat(count).Split("{0}", 2, StringSplitOptions.None);
        if (parts.Length != 2)
            return Ui.Label(MembershipBalance(count), 15, muted: true);

        var number = new Span { Text = count.ToString(Texts.Slovak) };
        number.SetDynamicResource(Span.FontFamilyProperty, "FontStrong");
        var balance = new FormattedString
        {
            Spans = { new Span { Text = parts[0] }, number, new Span { Text = parts[1] } }
        };
        foreach (var span in balance.Spans)
            span.SetDynamicResource(Span.TextColorProperty, "Muted");
        var label = Ui.Label("", 15, muted: true);
        label.FormattedText = balance;
        return label;
    }

    private static string MembershipDetail(Entitlement membership, string zone) => membership.Remaining is { } count
        ? $"{MembershipBalance(count)} · {MembershipExpiry(membership, zone)}" : MembershipExpiry(membership, zone);

    private static string MembershipExpiry(Entitlement membership, string zone) =>
        $"{Texts.Get("ValidUntil")} {LocalTime(membership.ValidUntil.AddTicks(-1), zone):d. M. yyyy}";

    private static string MembershipBalance(int count) =>
        string.Format(Texts.Slovak, MembershipBalanceFormat(count), count);

    private static string MembershipBalanceFormat(int count) =>
        Texts.Get(count switch
        {
            1 => "MembershipBalanceOne",
            >= 2 and <= 4 => "MembershipBalanceFew",
            _ => "MembershipBalance"
        });

    private static string MembershipAvailability(Entitlement[] memberships, EntryPartnerOffer[] partners, DateTimeOffset now)
    {
        if (partners.Length > 0) return "PartnerEntryAvailable";
        var statuses = memberships.Select(membership => membership.StatusAt(now)).ToArray();
        if (statuses.Contains(MembershipStatus.Scheduled)) return "MembershipScheduled";
        if (statuses.Contains(MembershipStatus.Exhausted)) return "MembershipExhausted";
        if (statuses.Contains(MembershipStatus.Expired)) return "MembershipExpired";
        return "NoMembership";
    }

    private static string CapacityLabel(Slot slot) => slot.Cancelled ? Texts.Get("Cancelled") :
        slot.Held >= slot.Capacity ? Texts.Get("Full") : $"{slot.Capacity - slot.Held} {Texts.Get("FreePlaces")}";

    private static string VisitLabel(Visit v)
    {
        var end = v.ExitedAt is { } ended ? LocalTime(ended, v.TimeZoneId).ToString("HH:mm", Texts.Slovak) :
            Texts.Get(v.ClosedAt.HasValue ? "UnknownExit" : "ActiveVisit");
        return $"{v.GymName}\n{LocalTime(v.EnteredAt, v.TimeZoneId):d.M. HH:mm} · {end}";
    }

    private static DateTimeOffset LocalTime(DateTimeOffset instant, string zone) =>
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(instant, zone);
    private static DateOnly LocalDate(DateTimeOffset instant, string zone) => Rules.LocalDate(instant, zone);
    private static DateTimeOffset InGym(DateOnly day, string zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, TimeZoneInfo.FindSystemTimeZoneById(zone).GetUtcOffset(local));
    }

    private sealed class QrDrawable(bool[,] matrix) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var size = matrix.GetLength(0);
            var step = MathF.Floor(MathF.Min(dirtyRect.Width, dirtyRect.Height) / (size + 8));
            var left = dirtyRect.Center.X - (size + 8) * step / 2;
            var top = dirtyRect.Center.Y - (size + 8) * step / 2;
            canvas.FillColor = Colors.White;
            canvas.FillRectangle(left, top, (size + 8) * step, (size + 8) * step);
            canvas.FillColor = Colors.Black;
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                    if (matrix[x, y])
                        canvas.FillRectangle(left + (x + 4) * step, top + (y + 4) * step, step, step);
        }
    }
}
