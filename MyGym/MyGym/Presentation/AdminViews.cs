using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private FeaturePage DelegatedPage() => Page("GymManagement", async ct =>
    {
        var gym = (await gyms.SearchGymsAsync("", ct)).Single(g => g.Id == Gym.Id);
        var stack = Ui.Stack(Ui.Label(gym.Name, 28, true));
        Add(Permission.AccessApprove, "AccessRequests", AccessRequestsPage);
        Add(Permission.MembershipPair, "MembershipPair", MembershipAdminPage);
        Add(Permission.MembershipManage, "MembershipProducts", () => MembershipProductsPage(gym));
        Add(Permission.EntryConfirm, "PartnerEntries", () => PartnerEntriesPage(gym));
        Add(Permission.VisitCorrect, "VisitCorrection", VisitsAdminPage);
        Add(Permission.ScheduleManage | Permission.AttendanceManage, "ManageSlots", SlotsAdminPage);
        Add(Permission.CatalogManage, "Equipment", EquipmentPage);
        Add(Permission.ThemeManage, "Theme", ThemeEditPage);
        Add(Permission.ThemeManage, "ButtonAppearance", ButtonAppearancePage);
        if ((gym.Permissions & Permission.Admin) != 0)
            stack.Add(UI.Button("Grants", () => PushAsync(GrantsPage())));
        if (stack.Children.Count == 1)
            throw new GymException(ErrorCode.Forbidden, "PermissionRequired");
        return stack;

        void Add(Permission permission, string label, Func<FeaturePage> open)
        {
            if (Rules.CanManage(gym.Permissions, permission))
                stack.Add(UI.Button(label, () => PushAsync(open())));
        }
    });

    private FeaturePage AccessRequestsPage()
    {
        FeaturePage? page = null;
        page = Page("AccessRequests", async ct =>
        {
            var requests = await delegated.GetAccessRequestsAsync(Gym.Id, ct);
            var stack = Ui.Stack(Ui.Label("AccessRequests", 28, true));
            foreach (var request in requests.Where(r => r.Person.Id != Session.Person.Id))
            {
                var actions = request.Status == AccessStatus.Approved
                    ? new[] { Action("Revoke", AccessStatus.Revoked) }
                    : new[] { Action("Approve", AccessStatus.Approved), Action("Reject", AccessStatus.Rejected) };
                stack.Add(Ui.Card(Ui.Stack(Ui.Label(request.Person.Name, 18, true), Ui.Label(request.Person.Email),
                    Ui.Label(request.Status.ToString(), muted: true), Ui.Row(actions))));
                Button Action(string title, AccessStatus value) => UI.Button(title, async () =>
                {
                    await delegated.DecideAccessAsync(Gym.Id, request.Person.Id, value);
                    await page!.ReloadAsync();
                }, value == AccessStatus.Approved);
            }
            if (stack.Children.Count == 1) stack.Add(Ui.Label("NoRequests"));
            return stack;
        });
        return page;
    }

    private FeaturePage MembershipAdminPage()
    {
        FeaturePage? page = null;
        var search = "";
        page = Page("MembershipPair", async ct =>
        {
            var list = await memberships.FindMembersAsync(Gym.Id, search, ct);
            var input = Ui.Entry("Search", search);
            var stack = Ui.Stack(Ui.Label("MembershipPair", 28, true),
                Ui.Row(input, UI.Button("Search", async () => { search = input.Text ?? ""; await page!.ReloadAsync(); })));
            foreach (var member in list)
            {
                var card = Ui.Stack(Ui.Label(member.Name, 18, true), Ui.Label(member.MemberNumber, muted: true));
                if (member.LinkedUserId is null)
                    card.Add(UI.Button("Pair", async () =>
                    {
                        var email = await UI.PromptAsync("Pair", "EnterExactEmail", keyboard: Keyboard.Email);
                        if (email is null) return;
                        await memberships.PairMembershipAsync(Gym.Id, member.Id, email);
                        await page!.ReloadAsync();
                    }, true));
                else
                    card.Add(Ui.Label("Paired"));
                stack.Add(Ui.Card(card));
            }
            return stack;
        });
        return page;
    }

    private FeaturePage VisitsAdminPage() => Page("VisitCorrection", async ct =>
    {
        var entries = await visits.GetGymVisitsAsync(Gym.Id, ct);
        var stack = Ui.Stack(Ui.Label("VisitCorrection", 27, true));
        foreach (var v in entries)
            stack.Add(Ui.Card(UI.Button(VisitLabel(v), () => PushAsync(EditVisitPage(v)))));
        if (entries.Length == 0) stack.Add(Ui.Label("NoVisits"));
        return stack;
    });

    private FeaturePage EditVisitPage(Visit visit) => StaticPage("VisitCorrection", () =>
    {
        var entered = LocalTime(visit.EnteredAt, visit.TimeZoneId);
        var exit = visit.ExitedAt.HasValue ? LocalTime(visit.ExitedAt.Value, visit.TimeZoneId) : entered;
        var selectedDay = new DatePicker { Date = exit.Date };
        var selectedTime = new TimePicker { Time = exit.TimeOfDay };
        var unknown = new CheckBox { IsChecked = visit.ExitedAt is null };
        SemanticProperties.SetDescription(unknown, Texts.Get("UnknownExit"));
        var reason = Ui.Editor("Reason");
        return Ui.Stack(Ui.Label("VisitCorrection", 28, true), Ui.Label(VisitLabel(visit)),
            Ui.Card(Ui.Stack(Ui.Row(Ui.Label("UnknownExit"), unknown), Ui.Row(selectedDay, selectedTime), reason,
                UI.Button("Save", async () =>
                {
                    DateTimeOffset? corrected = null;
                    if (!unknown.IsChecked && selectedDay.Date is { } day && selectedTime.Time is { } time)
                    {
                        var local = day.Date.Add(time);
                        var zone = TimeZoneInfo.FindSystemTimeZoneById(visit.TimeZoneId);
                        Rules.Require(!zone.IsInvalidTime(local), ErrorCode.Validation, "InvalidTime");
                        corrected = new(local, zone.GetUtcOffset(local));
                    }
                    await visits.CorrectVisitAsync(new(visit.Id, corrected, reason.Text ?? "", visit.Version));
                    await BackAsync();
                }, true))));
    });

    private FeaturePage SlotsAdminPage() => Page("ManageSlots", async ct =>
    {
        var list = await bookings.GetSlotsAsync(Gym.Id, Now.AddDays(-21), Now.AddDays(120), ct);
        var stack = Ui.Stack(Ui.Label("ManageSlots", 29, true));
        if (Rules.CanManage(Gym.Permissions, Permission.ScheduleManage))
            stack.Add(UI.Button("CreateSlot", () => PushAsync(SlotEditPage(null)), true));
        foreach (var slot in list)
            stack.Add(Ui.Card(UI.Button($"{slot.Name}\n{LocalTime(slot.Start, Gym.TimeZoneId):d.M. HH:mm} · {CapacityLabel(slot)}",
                () => PushAsync(SlotAdminPage(slot.Id)))));
        return stack;
    });

    private FeaturePage SlotAdminPage(Guid id)
    {
        FeaturePage? page = null;
        page = Page("ManageSlot", async ct =>
        {
            var slot = await bookings.GetSlotAsync(id, ct);
            var pending = await bookings.GetSlotBookingsAsync(id, ct);
            var stack = Ui.Stack(Ui.Label(slot.Name, 29, true), Ui.Label(CapacityLabel(slot)));
            if (slot.Start > Now && !slot.Cancelled &&
                (Rules.CanManage(Gym.Permissions, Permission.ScheduleManage) || slot.TrainerId == Session.Person.Id))
            {
                stack.Add(UI.Button("EditSlot", () => PushAsync(SlotEditPage(slot))));
                stack.Add(UI.Button("CancelSlot", async () =>
                {
                    if (!await UI.ConfirmAsync("CancelSlot", "CancelSlotQuestion")) return;
                    await bookings.SaveSlotAsync(new(slot.Id, slot.GymId, slot.Name, slot.Kind, slot.Start, slot.End,
                        slot.Deadline, slot.TrainerId, slot.Capacity, slot.PenaltyThreshold, slot.Version, true));
                    await page!.ReloadAsync();
                }));
            }
            foreach (var booking in pending)
            {
                var card = Ui.Stack(Ui.Label(booking.Person.Name, 17, true),
                    Ui.Label(booking.Status.ToString()), Ui.Label(booking.Attendance.ToString(), muted: true));
                if (booking.Status == BookingStatus.PendingApproval && slot.Start > Now &&
                    (booking.Kind != RequestKind.OverCapacity || slot.TrainerId == Session.Person.Id))
                    card.Add(Ui.Row(Decision(true), Decision(false)));
                if (booking.Status == BookingStatus.Confirmed && slot.End <= Now &&
                    (Rules.CanManage(Gym.Permissions, Permission.AttendanceManage) || slot.TrainerId == Session.Person.Id))
                    card.Add(Ui.Row(Record(Attendance.Attended), Record(Attendance.NoShow), Record(Attendance.Unknown)));
                stack.Add(Ui.Card(card));
                Button Decision(bool approved) => UI.Button(approved ? "Approve" : "Reject", async () =>
                {
                    await bookings.DecideBookingAsync(booking.Id, booking.Version, approved); await page!.ReloadAsync();
                }, approved);
                Button Record(Attendance value) => UI.Button(value.ToString(), async () =>
                {
                    await bookings.MarkAttendanceAsync(booking.Id, booking.Version, value); await page!.ReloadAsync();
                });
            }
            if (pending.Length == 0) stack.Add(Ui.Label("NoBookings"));
            return stack;
        });
        return page;
    }

    private FeaturePage SlotEditPage(Slot? editing) => Page("EditSlot", async ct =>
    {
        var localStart = LocalTime(editing?.Start ?? Now.AddDays(1), Gym.TimeZoneId);
        var date = new DatePicker { Date = localStart.Date };
        var start = new TimePicker { Time = localStart.TimeOfDay };
        var name = Ui.Entry("Name", editing?.Name);
        var kind = Ui.Picker("SlotType", Enum.GetValues<SlotKind>(), k => Texts.Get(k.ToString()), (int)(editing?.Kind ?? SlotKind.Group));
        var minutes = Ui.Entry("DurationMinutes", (editing is null ? 60 : (int)(editing.End - editing.Start).TotalMinutes).ToString(Texts.Slovak), Keyboard.Numeric);
        var deadline = Ui.Entry("DeadlineMinutes", (editing is null ? 120 : (int)(editing.Start - editing.Deadline).TotalMinutes).ToString(Texts.Slovak), Keyboard.Numeric);
        var capacity = Ui.Entry("Capacity", (editing?.Capacity ?? 8).ToString(Texts.Slovak), Keyboard.Numeric);
        var threshold = Ui.Entry("PenaltyThreshold", (editing?.PenaltyThreshold ?? 2).ToString(Texts.Slovak), Keyboard.Numeric);
        Person[] coaches = [];
        if ((Gym.Permissions & Permission.Admin) != 0)
            coaches = (await delegated.GetGrantsAsync(Gym.Id, ct)).Where(g => (g.Permissions & Permission.Coach) != 0).Select(g => g.Person).ToArray();
        var coach = Ui.Picker("Coach", new[] { Texts.Get("NoCoach") }.Concat(coaches.Select(c => c.Name)),
            c => c, 1 + Array.FindIndex(coaches, c => c.Id == editing?.TrainerId));
        var fields = Ui.Stack(name, kind, Ui.Row(date, start), Ui.Row(minutes, deadline), Ui.Row(capacity, threshold));
        if (coaches.Length > 0) fields.Add(coach);
        return Ui.Stack(Ui.Label(editing is null ? "CreateSlot" : "EditSlot", 28, true), Ui.Card(fields),
            UI.Button("Save", async () =>
            {
                if (date.Date is not { } day || start.Time is not { } time) return;
                var scheduled = day.Date.Add(time);
                var zone = TimeZoneInfo.FindSystemTimeZoneById(Gym.TimeZoneId);
                Rules.Require(!zone.IsInvalidTime(scheduled), ErrorCode.Validation, "InvalidTime");
                var instant = new DateTimeOffset(scheduled, zone.GetUtcOffset(scheduled));
                var trainer = coaches.Length == 0 ? editing?.TrainerId : coach.SelectedIndex > 0 ? coaches[coach.SelectedIndex - 1].Id : null;
                var result = await bookings.SaveSlotAsync(new(editing?.Id, Gym.Id, name.Text ?? "",
                    (SlotKind)kind.SelectedIndex, instant, instant.AddMinutes(ParseInt(minutes.Text ?? "")),
                    instant.AddMinutes(-ParseInt(deadline.Text ?? "")), trainer, ParseInt(capacity.Text ?? ""),
                    ParseInt(threshold.Text ?? ""), editing?.Version ?? 0, false));
                await BackAsync();
                if (editing is null) await PushAsync(SlotAdminPage(result.Id));
            }, true));
    });

    private FeaturePage ThemeEditPage() => Page("Theme", async ct =>
    {
        var current = await gyms.GetThemeAsync(Gym.Id, ct);
        var logo = Ui.Entry("GymLogo", current.Logo);
        var fontKeys = new[] { "OpenSans", "System" };
        var font = Ui.Picker("Font", fontKeys, key => key == "System" ? Texts.Get("NativeFont") : "Open Sans",
            Math.Max(0, Array.IndexOf(fontKeys, current.FontKey)));
        var cardRadius = Ui.Entry("CardCornerRadius", Number((decimal)ThemeRules.CardCornerRadius(current)), Keyboard.Numeric);
        var buttonRadius = Ui.Entry("ButtonCornerRadius", ThemeRules.ButtonCornerRadius(current).ToString(Texts.Slovak), Keyboard.Numeric);
        var radiusFields = Ui.Stack(ThemeField("CardCornerRadius", cardRadius), ThemeField("ButtonCornerRadius", buttonRadius),
            Ui.Label(string.Format(Texts.Slovak, Texts.Get("CornerRadiusRange"), ThemeRules.MaximumCornerRadius), 12, muted: true));
        radiusFields.Spacing = 4;
        bool?[] outlineModes = [null, true, false];
        var outline = current.CardOutline;
        var outlineMode = Ui.Picker("CardOutline", outlineModes, enabled => Texts.Get(enabled switch
        {
            true => "CardOutlineOn", false => "CardOutlineOff", _ => "CardOutlineDefault"
        }), Array.IndexOf(outlineModes, outline?.Enabled));
        var lightOutline = Ui.Entry("CardOutlineLight", outline?.LightColor);
        var darkOutline = Ui.Entry("CardOutlineDark", outline?.DarkColor);
        var outlineFields = Ui.Stack(Ui.Label("CardOutline", 15, true), outlineMode,
            ThemeField("CardOutlineLight", lightOutline), ThemeField("CardOutlineDark", darkOutline),
            Ui.Label("CardOutlineHelp", 12, muted: true));
        outlineFields.Spacing = 4;
        var light = PaletteFields(current.Light);
        var dark = PaletteFields(current.Dark);
        Button? preview = null;
        preview = UI.Button("Preview", () =>
        {
            var candidate = Draft();
            if (Foreground() is FeaturePage page)
            {
                var close = UI.Button("Close", () => { page.DismissSheet(); return Task.CompletedTask; }, true);
                var sample = Ui.Card(Ui.Stack(Ui.Label(candidate.Logo, 26, true), close));
                ThemeManager.ApplyPreviewTheme(sample, candidate);
                page.ShowSheet(Ui.Label("Preview", 22, true), sample, opener: preview);
            }
            return Task.CompletedTask;
        });
        return Ui.Stack(Ui.Label("Theme", 29, true), Ui.Card(Ui.Stack(logo, font, radiusFields, outlineFields)),
            Ui.Label("Light", 18, true), Ui.Card(light.View), Ui.Label("Dark", 18, true), Ui.Card(dark.View),
            preview, UI.Button("Save", async () =>
            {
                theme.ApplySavedTheme(await delegated.SaveThemeAsync(Draft()));
                await BackAsync();
            }, true));

        GymTheme Draft()
        {
            var candidate = current with
            {
                Logo = logo.Text ?? "", FontKey = fontKeys[font.SelectedIndex],
                CardRadius = (double)(ParseNumber(cardRadius.Text) ?? -1), ButtonRadius = ParseInt(buttonRadius.Text ?? ""),
                CardOutline = new(outlineMode.SelectedIndex < 0 ? outline?.Enabled : outlineModes[outlineMode.SelectedIndex],
                    ColorOverride(lightOutline.Text), ColorOverride(darkOutline.Text)),
                Light = light.Read(), Dark = dark.Read()
            };
            Rules.Require(ThemeRules.IsValid(candidate), ErrorCode.Validation, "InvalidTheme");
            return candidate;
        }

        static (View View, Func<Palette> Read) PaletteFields(Palette p)
        {
            var colors = new (string, string)[] { ("ThemeBackground",p.Background), ("ThemeSurface",p.Surface), ("ThemeText",p.Text),
                ("ThemeMuted",p.Muted), ("ThemeAccent",p.Accent), ("ThemeOnAccent",p.OnAccent), ("ThemeError",p.Error), ("ThemeBorder",p.Border) };
            var items = colors.Select(pair => Ui.Entry(pair.Item1, pair.Item2)).ToArray();
            return (Ui.Stack(colors.Select((pair, index) => (View)Ui.Row(Ui.Label(pair.Item1), items[index])).ToArray()),
                () => new(items[0].Text ?? "", items[1].Text ?? "", items[2].Text ?? "", items[3].Text ?? "",
                    items[4].Text ?? "", items[5].Text ?? "", items[6].Text ?? "", items[7].Text ?? ""));
        }
    });

    private FeaturePage ButtonAppearancePage() => LayoutPage("ButtonAppearance", async ct =>
    {
        Rules.Require(Rules.CanManage(Gym.Permissions, Permission.ThemeManage), ErrorCode.Forbidden, "PermissionRequired");
        var current = await gyms.GetThemeAsync(Gym.Id, ct);
        var radius = Ui.Entry("ButtonCornerRadius", ThemeRules.ButtonCornerRadius(current).ToString(Texts.Slovak), Keyboard.Numeric);
        var shape = Ui.Stack(ThemeField("ButtonCornerRadius", radius),
            Ui.Label(string.Format(Texts.Slovak, Texts.Get("CornerRadiusRange"), ThemeRules.MaximumCornerRadius), 12, muted: true));
        shape.Spacing = 4;
        var light = ColorFields(current.Buttons?.Light);
        var dark = ColorFields(current.Buttons?.Dark);
        var fields = Ui.Stack(Ui.Card(shape), Ui.Label("Light", 18, true), Ui.Card(light.View),
            Ui.Label("Dark", 18, true), Ui.Card(dark.View), Ui.Label("ButtonColorHelp", 12, muted: true));

        var preview = UI.OutlineButton("Preview", () =>
        {
            var candidate = BuildTheme();
            if (Foreground() is FeaturePage page)
            {
                var button = UI.Button("Close", () => { page.DismissSheet(); return Task.CompletedTask; }, true);
                var sample = Ui.Card(button);
                ThemeManager.ApplyPreviewTheme(sample, candidate);
                page.ShowSheet(Ui.Label("Preview", 22, true), sample);
            }
            return Task.CompletedTask;
        });
        var save = UI.Button("Save", async () =>
        {
            theme.ApplySavedTheme(await delegated.SaveThemeAsync(BuildTheme()));
            await BackAsync();
        }, true);
        var actions = Ui.Stack(preview, save);
        actions.Spacing = 8;
        actions.Margin = new Thickness(20, 4, 20, 14);
        return new FeatureContent(FeaturePage.Scroll(fields), Footer: actions);

        GymTheme BuildTheme()
        {
            var changed = current with
            {
                ButtonRadius = ParseInt(radius.Text ?? ""),
                Buttons = new(light.Read(), dark.Read())
            };
            Rules.Require(ThemeRules.IsValid(changed), ErrorCode.Validation, "InvalidButtonAppearance");
            return changed;
        }

        static (View View, Func<ButtonColors> Read) ColorFields(ButtonColors? colors)
        {
            var fill = Ui.Entry("#RRGGBB", colors?.Background);
            var text = Ui.Entry("#RRGGBB", colors?.Text);
            SemanticProperties.SetDescription(fill, Texts.Get("ButtonFillColor"));
            SemanticProperties.SetDescription(text, Texts.Get("ButtonTextColor"));
            var stack = Ui.Stack(ThemeField("ButtonFillColor", fill), ThemeField("ButtonTextColor", text));
            stack.Spacing = 4;
            return (stack, () => new(ColorOverride(fill.Text), ColorOverride(text.Text)));
        }
    });

    private static string? ColorOverride(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static View ThemeField(string title, Entry entry)
    {
        var label = Ui.Label(title);
        label.VerticalOptions = LayoutOptions.Center;
        return Ui.Row(label, entry);
    }

    private FeaturePage GrantsPage() => Page("Grants", async ct =>
    {
        var list = await delegated.GetGrantsAsync(Gym.Id, ct);
        var stack = Ui.Stack(Ui.Label("Grants", 29, true));
        foreach (var item in list.Where(item => (item.Permissions & Permission.Admin) == 0 && item.Person.Id != Session.Person.Id))
            stack.Add(Ui.Card(UI.Button($"{item.Person.Name}\n{item.Person.Email}", () => PushAsync(GrantPage(item)))));
        return stack;
    });

    private FeaturePage GrantPage(Grant grant) => StaticPage("Grants", () =>
    {
        var permissions = Enum.GetValues<Permission>().Where(p => p is not (Permission.None or Permission.Admin)).ToArray();
        var stack = Ui.Stack(Ui.Label(grant.Person.Name, 28, true));
        var choices = new List<(Permission Key, CheckBox Check)>();
        foreach (var permission in permissions)
        {
            var check = new CheckBox { IsChecked = (grant.Permissions & permission) != 0 };
            SemanticProperties.SetDescription(check, Texts.Get("Permission" + permission));
            choices.Add((permission, check));
            stack.Add(Ui.Row(Ui.Label("Permission" + permission), check));
        }
        stack.Add(UI.Button("Save", async () =>
        {
            var flags = choices.Where(c => c.Check.IsChecked).Aggregate(Permission.None, (current, item) => current | item.Key);
            await delegated.SetGrantAsync(Gym.Id, grant.Person.Id, flags);
            await BackAsync();
        }, true));
        return stack;
    });
}
