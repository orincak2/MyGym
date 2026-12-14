using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private async Task<View> ProfileViewAsync(Func<CancellationToken, Task<InboxMessage[]>> readInbox, CancellationToken ct)
    {
        var person = Session.Person;
        var inboxRequest = readInbox(ct);
        var activeRequest = coaching.GetCoachingAsync(ct);
        await Task.WhenAll(inboxRequest, activeRequest);
        var inbox = await inboxRequest;
        var unread = inbox.Count(message => !message.Read);
        var active = await activeRequest;
        var link = active.FirstOrDefault(a => a.Client.Id == person.Id);
        var initials = string.Concat(person.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2)
            .Select(part => char.ToUpper(part[0], Texts.Slovak)));
        var monogram = Ui.Label(initials, 20, true);
        monogram.HorizontalTextAlignment = TextAlignment.Center;
        monogram.VerticalTextAlignment = TextAlignment.Center;
        monogram.SetDynamicResource(Label.TextColorProperty, "OnAccent");
        var badge = new Border { WidthRequest = 54, HeightRequest = 54, Content = monogram, StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 27 } };
        badge.SetDynamicResource(VisualElement.BackgroundColorProperty, "Accent");
        var identityBlock = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(1), new(GridLength.Star)], ColumnSpacing = 14 };
        identityBlock.Add(badge);
        identityBlock.Add(Ui.Divider(true), 1);
        var nameAndEmail = Ui.Stack(Ui.Label(person.Name, 19, true), Ui.Label(person.Email, 13, muted: true)); nameAndEmail.Spacing = 4;
        identityBlock.Add(nameAndEmail, 2);
        var stack = Ui.Stack(Ui.Label("Profile", 32, true), Ui.Card(identityBlock));
        stack.Add(Ui.Card(Ui.Stack(
            UI.MenuRow("ActiveGym", "Training", () => PushAsync(GymPickerPage()), Gym.Name), Ui.Divider(),
            UI.MenuRow("Account", "Profile", () => PushAsync(AccountPage())), Ui.Divider(),
            UI.MenuRow(unread > 0 ? $"{Texts.Get("Notifications")} ({unread})" : "Notifications", "Bell", () => PushAsync(NotificationsPage())))));
        if (link is not null)
            stack.Add(Ui.Card(Ui.Stack(Ui.Label("MyCoach", 18, true), Ui.Label(link.Trainer.Name),
                UI.Button("EndCoaching", () => EndCoachAsync(link.Id)))));
        if ((Gym.Permissions & Permission.Coach) != 0)
            stack.Add(UI.Button(_coachingMode ? "PersonalMode" : "CoachMode", () =>
            {
                _coachingMode = !_coachingMode;
                _client = null;
                ShowShell();
                return Task.CompletedTask;
            }, true));
        if ((Gym.Permissions & ~Permission.Coach) != Permission.None)
            stack.Add(UI.Button("GymManagement", () => PushAsync(DelegatedPage())));
        if (_iconWarning is not null)
            stack.Add(Ui.Card(Ui.Stack(Ui.Label(_iconWarning), UI.Button("Retry", async () =>
            {
                await UpdateIconAsync(Gym);
                if (Foreground() is FeaturePage page) await page.ReloadAsync();
            }))));
        var signout = UI.MenuRow("SignOut", "Logout", SignOutAsync); signout.Margin = new Thickness(0, 65, 0, 0);
        stack.Add(signout);
        return stack;
    }

    private FeaturePage AccountPage() => StaticPage("Account", () =>
        Ui.Stack(Ui.Label("Account", 29, true), Ui.Card(Ui.Stack(Ui.Label(Session.Person.Name, 20, true),
            Ui.Label(Session.Person.Email), Ui.Label("Verified", muted: true))),
            Ui.Card(Ui.Stack(Ui.Label("SignInMethod", 18, true), Ui.Label(Session.Provider == Provider.Email
                ? "E-mail" : Session.Provider.ToString()))),
            mode.Mode == DataMode.Rest ? UI.TextButton("LinkedProviders", () => PushAsync(LinkedProvidersPage())) : new ContentView(),
            UI.TextButton("Appearance", () => PushAsync(AppearancePage())),
            UI.TextButton("PersonalRest", () => PushAsync(RestPreferencesPage())),
            Demo is null ? new ContentView() : UI.TextButton("DemoPanel", () => PushAsync(DemoPage())),
            UI.TextButton("About", () => PushAsync(AboutPage()))), tabs: true);

    private FeaturePage LinkedProvidersPage()
    {
        FeaturePage? page = null;
        page = Page("LinkedProviders", async ct =>
        {
            var providers = (await socialSignIn.GetProvidersAsync(ct))
                .Where(status => status.Provider != Provider.Apple || OperatingSystem.IsIOS()).ToArray();
            var content = Ui.Stack(Ui.Label("LinkedProviders", 29, true));
            if (providers.Length == 0)
                content.Add(Ui.Label("ProviderNotConfigured", muted: true));
            foreach (var status in providers)
            {
                var name = status.Provider.ToString();
                content.Add(status.Linked
                    ? Ui.Card(Ui.Stack(Ui.Label(name, 18, true), Ui.Label("ProviderLinked", muted: true)))
                    : UI.OutlineButton(string.Format(Texts.Slovak, Texts.Get("LinkProvider"), name), async () =>
                    {
                        if (await socialSignIn.AuthenticateAsync(status.Provider, link: true))
                            await page!.ReloadAsync();
                    }));
            }
            return content;
        }, tabs: true);
        return page;
    }

    private FeaturePage AppearancePage() => StaticPage("Appearance", () =>
    {
        var settings = new[] { AppTheme.Unspecified, AppTheme.Light, AppTheme.Dark };
        var app = Microsoft.Maui.Controls.Application.Current!;
        var index = Array.IndexOf(settings, app.UserAppTheme);
        var picker = Ui.Picker("Appearance", new[] { "SystemTheme", "Light", "Dark" }, Texts.Get, index);
        var content = Ui.Stack(Ui.Label("Appearance", 28, true), Ui.Card(picker), UI.Button("Save", async () =>
        {
            app.UserAppTheme = settings[picker.SelectedIndex];
            Preferences.Default.Set("mygym.app.theme", (int)app.UserAppTheme);
            theme.Refresh();
            await BackAsync();
        }, true));
        if (Rules.CanManage(Gym.Permissions, Permission.ThemeManage))
            content.Add(Ui.Card(UI.MenuRow("ButtonAppearance", "Filter", () => PushAsync(ButtonAppearancePage()))));
        return content;
    });

    private FeaturePage RestPreferencesPage() => StaticPage("PersonalRest", () =>
    {
        var input = Ui.Entry("RestSeconds", Preferences.Default.Get("mygym.rest.seconds", 90).ToString(Texts.Slovak), Keyboard.Numeric);
        var noRest = new CheckBox { IsChecked = input.Text == "0" };
        SemanticProperties.SetDescription(noRest, Texts.Get("DisableRest"));
        return Ui.Stack(Ui.Label("PersonalRest", 28, true), Ui.Card(Ui.Stack(
            Ui.Row(Ui.Label("DisableRest"), noRest), input)),
            UI.Button("Save", async () =>
            {
                var seconds = noRest.IsChecked ? 0 : ParseInt(input.Text ?? "");
                Rules.Require(seconds >= 0 && seconds <= 7200, ErrorCode.Validation, "InvalidTime");
                Preferences.Default.Set("mygym.rest.seconds", seconds);
                await BackAsync();
            }, true));
    });

    private FeaturePage NotificationsPage() => Page("Notifications", async ct =>
    {
        var prefs = await notifications.GetNotificationPreferencesAsync(ct);
        var push = new Switch { IsToggled = prefs.Push };
        var email = new Switch { IsToggled = prefs.Email };
        SemanticProperties.SetDescription(push, Texts.Get("Push"));
        SemanticProperties.SetDescription(email, Texts.Get("E-mail"));
        var gate = new SemaphoreSlim(1);
        var stack = Ui.Stack(Ui.Label("Notifications", 24, true),
            Ui.Card(Ui.Stack(ToggleRow("Push upozornenia", "Bell", push), Ui.Divider(), ToggleRow("E-mailové upozornenia", "Mail", email))),
            Ui.Card(UI.MenuRow("Inbox", "Bell", () => PushAsync(InboxPage())), 10),
            UI.TextButton("SystemSettings", () => { AppInfo.Current.ShowSettingsUI(); return Task.CompletedTask; }));
        push.Toggled += async (_, _) => await SaveAsync(); email.Toggled += async (_, _) => await SaveAsync();
        if (mode.IsDemo) stack.Add(Ui.Label("SimulatedDelivery", 12, muted: true));
        async Task SaveAsync()
        {
            await gate.WaitAsync();
            try { await UI.GuardAsync(() => notifications.SaveNotificationPreferencesAsync(new(push.IsToggled, email.IsToggled))); }
            finally { gate.Release(); }
        }
        View ToggleRow(string title, string icon, Switch input)
        {
            input.SetDynamicResource(Switch.OnColorProperty, "Accent");
            var row = new Grid { ColumnDefinitions = [new(26), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 12 };
            row.Add(Ui.Icon(icon, 22)); var text = Ui.Label(title, 15, true); text.VerticalOptions = LayoutOptions.Center;
            row.Add(text, 1); row.Add(input, 2); return row;
        }
        return stack;
    }, tabs: true);

    private FeaturePage InboxPage() => Page("Inbox", async ct =>
    {
        var messages = await notifications.GetInboxAsync(ct);
        var stack = Ui.Stack(Ui.Label("Inbox", 29, true));
        foreach (var message in messages)
        {
            var row = new Grid { ColumnDefinitions = [new(8), new(GridLength.Star), new(20)], ColumnSpacing = 10 };
            var dot = new BoxView { WidthRequest = 6, HeightRequest = 6, CornerRadius = 3, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 6, 0, 0), IsVisible = !message.Read };
            dot.SetDynamicResource(BoxView.ColorProperty, "Accent"); row.Add(dot);
            var text = Ui.Stack(Ui.Label(message.Title, 16, true), Ui.Label(message.Body, 14),
                Ui.Label($"{LocalTime(message.CreatedAt, Gym.TimeZoneId):d.M. HH:mm}", 12, muted: true)); text.Spacing = 3;
            row.Add(text, 1); row.Add(Ui.Icon("Next", 16), 2);
            stack.Add(UI.Tap(Ui.Card(row, 12), message.Title, () => OpenMessageAsync(message)));
        }
        if (messages.Length == 0) stack.Add(Ui.Label("NoMessages"));
        return stack;
    }, tabs: true);

    private async Task OpenMessageAsync(InboxMessage message)
    {
        await notifications.MarkReadAsync(message.Id);
        if (message.GymId is { } id && id != Gym.Id && message.Kind is "booking" or "slot" or "access")
        {
            await SelectGymAsync(id);
            if (_gym?.Id != id) return;
        }
        if (message.Kind is "booking" or "slot" && message.TargetId is { } slot)
            await PushAsync(SlotPage(slot));
        else if (message.Kind == "coach")
            await PushAsync(AccountPage());
        else if (message.Kind == "plan" && message.TargetId is { } planId)
        {
            var list = await plans.GetPlansAsync(Session.Person.Id);
            if (list.Assigned.SingleOrDefault(a => a.Id == planId) is { } plan)
                await PushAsync(PlanPage(Session.Person.Id, plan.Plan.Id, plan.Id));
        }
        else if (Foreground() is FeaturePage page)
            await page.ReloadAsync();
    }

    private async Task<View> ClientsViewAsync(CancellationToken ct)
    {
        var list = (await coaching.GetCoachingAsync(ct)).Where(link => link.Trainer.Id == Session.Person.Id).ToArray();
        var stack = Ui.Stack(Ui.Label("Clients", 31, true), Ui.Label(Gym.Name, 15, muted: true),
            UI.TextButton("PersonalMode", () => { _coachingMode = false; _client = null; ShowShell(); return Task.CompletedTask; }));
        var search = Ui.Entry("Hľadať klienta"); stack.Add(Ui.Card(search, 6));
        var results = Ui.Stack(); stack.Add(results);
        search.TextChanged += (_, _) => Render(); Render();
        stack.Add(UI.Button("AddClient", () => PushAsync(AddClientPage()), true));
        return stack;

        void Render()
        {
            results.Clear();
            foreach (var link in list.Where(c => c.Client.Name.Contains(search.Text ?? "", StringComparison.CurrentCultureIgnoreCase)))
                results.Add(Ui.Card(UI.MenuRow(link.Client.Name, "Profile", () => PushAsync(ClientPage(link.Id)), link.Client.Email), 12));
            if (results.Children.Count == 0) results.Add(Ui.Label("NoClients", muted: true));
        }
    }

    private FeaturePage AddClientPage() => StaticPage("AddClient", () =>
    {
        var email = Ui.Entry("E-mail", keyboard: Keyboard.Email);
        var result = new ContentView();
        return Ui.Stack(Ui.Label("AddClient", 29, true), Ui.Card(Ui.Stack(email, UI.Button("Search", async () =>
        {
            var client = await coaching.FindClientAsync(Gym.Id, email.Text ?? "");
            if (client is null) { result.Content = Ui.Label("ClientNotFound"); return; }
            result.Content = Ui.Card(Ui.Stack(Ui.Label(client.Name, 19, true), Ui.Label(client.Email),
                UI.Button("ReviewAssignment", () => PushAsync(ConfirmClientPage(client)), true)));
        }, true))), result);
    });

    private FeaturePage ConfirmClientPage(Person client) => StaticPage("ReviewAssignment", () =>
        Ui.Stack(Ui.Label(client.Name, 29, true), Ui.Card(Ui.Stack(Ui.Label(client.Email), Ui.Label("CoachAccessDescription"))),
            UI.Button("AssignClient", async () =>
            {
                var link = await coaching.AssignClientAsync(Gym.Id, client.Id);
                await BackAsync(); await BackAsync();
                await PushAsync(ClientPage(link.Id));
            }, true)));

    private FeaturePage ClientPage(Guid linkId)
    {
        FeaturePage? page = null;
        var segment = 0;
        page = Page("Client", async ct =>
        {
            var link = (await coaching.GetCoachingAsync(ct)).SingleOrDefault(a => a.Id == linkId && a.Trainer.Id == Session.Person.Id)
                ?? throw new GymException(ErrorCode.Revoked, "CoachAccessEnded");
            _client = link.Client;
            var stack = Ui.Stack(Ui.Label(link.Client.Name, 25, true),
                UI.Segments(Segment("Plans", 0), Segment("History", 1), Segment("Progress", 2)));
            if (segment == 0)
            {
                var clientPlans = await plans.GetPlansAsync(link.Client.Id, ct);
                foreach (var plan in clientPlans.Own)
                    stack.Add(Ui.Card(UI.MenuRow(plan.Document.Name, "Training", () => PushAsync(PlanPage(link.Client.Id, plan.Id)), $"{plan.Document.Days.Sum(d => d.Items.Length)} cvikov"), 12));
                foreach (var assignment in clientPlans.Assigned)
                    stack.Add(Ui.Card(UI.MenuRow(assignment.Plan.Document.Name, "Training", () => PushAsync(PlanPage(link.Client.Id, assignment.Plan.Id, assignment.Id))), 12));
                stack.Add(UI.Button("AssignPlan", () => PushAsync(AssignPlanPage(link.Client)), true));
            }
            else if (segment == 1)
            {
                var history = await workouts.GetHistoryAsync(new(link.Client.Id), ct);
                foreach (var workout in history) stack.Add(WorkoutCard(workout));
                if (history.Length == 0) stack.Add(Ui.Label("NoHistory", muted: true));
            }
            else
            {
                var history = await workouts.GetHistoryAsync(new(link.Client.Id), ct);
                var options = history.SelectMany(w => w.Sets).Select(s => s.Option).DistinctBy(o => o.OptionId).ToArray();
                foreach (var option in options)
                    stack.Add(UI.Button($"{option.Name} · {OptionName(option)}", () => PushAsync(Page("Progress", async token =>
                        Ui.Stack(Ui.Label(link.Client.Name, 24, true), Ui.Label(option.Name, 19, true),
                            ProgressPanel(await workouts.GetHistoryAsync(new(link.Client.Id, OptionId: option.OptionId), token), option))))));
                if (options.Length == 0) stack.Add(Ui.Label("NoHistory"));
            }
            stack.Add(UI.Button("ClientWorkout", () => StartWorkoutAsync(link.Client.Id, Texts.Get("Training")), true));
            stack.Add(UI.TextButton("EndCoaching", () => EndCoachAsync(link.Id)));
            return stack;
        });
        return page;

        Button Segment(string title, int target) => UI.Button(title, async () =>
        {
            segment = target; await page!.ReloadAsync();
        }, segment == target);
    }

    private FeaturePage AssignPlanPage(Person client)
    {
        Guid? selected = null; FeaturePage? page = null;
        page = Page("AssignPlan", async ct =>
        {
            var content = await plans.GetPlansAsync(Session.Person.Id, ct);
            var stack = Ui.Stack(Ui.Label("AssignPlan", 26, true), Ui.Label(client.Name, 16, muted: true));
            foreach (var plan in content.Own)
            {
                var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(24)], ColumnSpacing = 10 };
                var text = Ui.Stack(Ui.Label(plan.Document.Name, 18, true), Ui.Label($"{plan.Document.Days.Sum(d => d.Items.Length)} cvikov", 14, muted: true)); text.Spacing = 3;
                row.Add(text); row.Add(Ui.Icon(selected == plan.Id ? "Check" : "Circle", 22, selected == plan.Id ? "Accent" : "Muted"), 1);
                var card = Ui.Card(row, 14); if (selected == plan.Id) card.SetDynamicResource(Border.StrokeProperty, "Accent");
                stack.Add(UI.Tap(card, plan.Document.Name, async () => { selected = plan.Id; await page!.ReloadAsync(); }));
            }
            if (content.Own.Length == 0) stack.Add(Ui.Label("NoPlans", muted: true));
            else
            {
                var assign = UI.Button("AssignPlan", async () =>
                {
                    var plan = content.Own.Single(p => p.Id == selected);
                    await plans.AssignPlanAsync(plan.Id, plan.VersionId, client.Id); await BackAsync();
                }, true); assign.IsEnabled = selected.HasValue; stack.Add(assign);
            }
            stack.Add(UI.OutlineButton("CreatePlan", () => PushAsync(PlanEditPage(Session.Person.Id, null))));
            return stack;
        });
        return page;
    }

    private async Task EndCoachAsync(Guid id)
    {
        if (!await UI.ConfirmAsync("EndCoaching", "EndCoachingQuestion")) return;
        await coaching.EndAssignmentAsync(id);
        _client = null;
        ShowShell();
    }

    private FeaturePage DemoPage() => StaticPage("DemoPanel", () =>
    {
        var demo = Demo ?? throw new GymException(ErrorCode.Forbidden, "DemoOnly");
        var emails = new[] { "martin", "peter", "lucia", "recepcia", "spravca", "caka", "zamietnuta", "alex", "marek" };
        var accounts = Ui.Picker("DemoAccount", emails, email => $"{email}@example.test");
        var choices = Enum.GetValues<DemoFault>();
        var fault = Ui.Picker("DemoFault", choices, value => Texts.Get("Fault" + value));
        var offset = Ui.Entry("AdvanceMinutes", "60", Keyboard.Numeric);
        return Ui.Stack(Ui.Label("DemoPanel", 30, true),
            Ui.Card(Ui.Stack(accounts, UI.Button("SwitchAccount", async () =>
            {
                await identity.SignOutAsync();
                await identity.SignInAsync(new($"{emails[accounts.SelectedIndex]}@example.test", "MyGym-demo-26"));
                await BootstrapAsync();
            }))),
            Ui.Card(Ui.Stack(fault, UI.Button("SetFault", async () =>
            {
                demo.FailNext(choices[fault.SelectedIndex]);
                await UI.NoticeAsync("DemoPanel", "FaultSet");
            }))),
            Ui.Card(Ui.Stack(offset, UI.Button("AdvanceClock", async () =>
            {
                demo.Advance(TimeSpan.FromMinutes(ParseInt(offset.Text ?? "")));
                await UI.NoticeAsync("DemoPanel", $"{Now.ToLocalTime():d.M.yyyy HH:mm}");
            }))),
            UI.Button("ResetDemo", async () =>
            {
                if (!await UI.ConfirmAsync("ResetDemo", "ResetDemoQuestion")) return;
                await demo.ResetAsync();
                await BootstrapAsync();
            }));
    });

    private FeaturePage AboutPage() => StaticPage("About", () =>
        Ui.Stack(Ui.Label("MyGym", 30, true), Ui.Label(mode.IsDemo ? "DemoAbout" : "RestAbout"),
            Ui.Card(Ui.Stack(Ui.Label("ContentLicense", 18, true), Ui.Label("ExerciseDataAttribution"),
                Ui.Label("© Gym visual — https://gymvisual.com/"), Ui.Label("ExerciseMediaPending", muted: true),
                UI.Button("LicenseText", () => PushAsync(Page("ContentLicense", async token =>
                {
                    await using var file = await FileSystem.OpenAppPackageFileAsync("licenses/exercises-dataset.txt");
                    using var reader = new StreamReader(file);
                    return Ui.Label(await reader.ReadToEndAsync(token), 14);
                })))))));
}
