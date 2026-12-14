using System.Globalization;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private FeaturePage MembershipProductsPage(Gym gym) => Page("MembershipProducts", async ct =>
    {
        var catalog = await memberships.GetMembershipProductsAsync(gym.Id, ct);
        var stack = Ui.Stack(Ui.Label("MembershipProducts", 28, true),
            UI.Button("AddMembershipProduct", () => PushAsync(EditMembershipProductPage(gym, null)), true),
            UI.TextButton("EntryAreaNames", () => PushAsync(EntryAreaNamesPage(gym))));
        foreach (var product in catalog)
        {
            var price = (product.PriceCents / 100m).ToString("0.00", Texts.Slovak);
            var term = Texts.Get(product.TermUnit == MembershipTermUnit.Months ? "MembershipMonthsShort" : "MembershipDaysShort");
            var limit = product.Entries switch
            {
                null => Texts.Get("UnlimitedEntries"),
                1 => $"1 {Texts.Get("MembershipOneEntry")}",
                >= 2 and <= 4 => $"{product.Entries} {Texts.Get("MembershipFewEntries")}",
                _ => $"{product.Entries} {Texts.Get("Entries")}"
            };
            var card = Ui.Stack(MembershipName(product.Name, 18), Ui.Label($"{price} € · {product.Duration} {term} · {limit}", muted: true));
            if (!product.Enabled) card.Add(Ui.Label("MembershipProductDisabled", muted: true));
            var edit = UI.TextButton("EditMembershipProduct", () => PushAsync(EditMembershipProductPage(gym, product)));
            card.Add(product.Enabled ? Ui.Row(edit, UI.TextButton("IssueMembership", () => PushAsync(IssueMembershipPage(gym, product)))) : edit);
            stack.Add(Ui.Card(card));
        }
        return stack;
    });

    private FeaturePage EditMembershipProductPage(Gym gym, MembershipProduct? editing)
    {
        var id = editing?.Id ?? Guid.NewGuid();
        var title = editing is null ? "AddMembershipProduct" : "EditMembershipProduct";
        return Page(title, async ct =>
        {
            var areaNames = await memberships.GetEntryAreasAsync(gym.Id, ct);
            var name = Ui.Entry("MembershipProductName", editing?.Name);
            name.MaxLength = 120;
            name.Placeholder = Texts.Get("MembershipNameExample");
            var kind = Ui.Picker("MembershipChargeKind", new[] { EntitlementKind.Time, EntitlementKind.Count },
                value => Texts.Get(value == EntitlementKind.Time ? "UnlimitedEntries" : "LimitedEntries"), (int)(editing?.Kind ?? EntitlementKind.Time));
            var duration = Ui.Entry("MembershipDuration", (editing?.Duration ?? 1).ToString(Texts.Slovak), Keyboard.Numeric);
            var unit = Ui.Picker("MembershipTermUnit", Enum.GetValues<MembershipTermUnit>(),
                value => Texts.Get(value == MembershipTermUnit.Days ? "MembershipDays" : "MembershipMonths"), (int)(editing?.TermUnit ?? MembershipTermUnit.Months));
            var entries = Ui.Entry("MembershipEntryCount", (editing?.Entries ?? 1).ToString(Texts.Slovak), Keyboard.Numeric);
            var entryField = MembershipField("MembershipEntryCount", entries);
            entryField.IsVisible = kind.SelectedIndex == (int)EntitlementKind.Count;
            kind.SelectedIndexChanged += (_, _) => entryField.IsVisible = kind.SelectedIndex == (int)EntitlementKind.Count;
            var price = Ui.Entry("MembershipPrice", editing is null ? null : (editing.PriceCents / 100m).ToString("0.00", Texts.Slovak), Keyboard.Numeric);
            price.Placeholder = 0m.ToString("0.00", Texts.Slovak);
            var (discount, discountField) = MembershipToggle("MembershipDiscounted", editing?.Discounted == true);
            var (enabled, enabledField) = MembershipToggle("MembershipProductEnabled", editing?.Enabled ?? true);
            var (areaFields, checkedAreas) = MembershipAreaSelection(areaNames, editing?.Areas ?? EntryArea.Fitness);
            var fields = Ui.Stack(MembershipField("MembershipProductName", name), MembershipField("MembershipChargeKind", kind),
                Ui.Row(MembershipField("MembershipDuration", duration), MembershipField("MembershipTermUnit", unit)),
                entryField, MembershipField("MembershipPrice", price), discountField, enabledField, areaFields);

            return Ui.Stack(Ui.Label(title, 28, true), Ui.Card(fields), UI.Button("Save", async () =>
            {
                var charge = (EntitlementKind)kind.SelectedIndex;
                var request = new MembershipProduct(id, gym.Id, editing?.Code ?? $"typ-{id:N}", name.Text?.Trim() ?? "",
                    charge, checkedAreas(), ReadMembershipPrice(price.Text), ParseInt(duration.Text ?? ""),
                    (MembershipTermUnit)unit.SelectedIndex, charge == EntitlementKind.Count ? ParseInt(entries.Text ?? "") : null,
                    discount.IsChecked, enabled.IsChecked);
                await memberships.SaveMembershipProductAsync(gym.Id, request);
                await BackAsync();
            }, true));
        });
    }

    private FeaturePage IssueMembershipPage(Gym gym, MembershipProduct product)
    {
        MembershipIssue? submitted = null;
        return StaticPage("IssueMembership", () =>
        {
            var email = Ui.Entry("EnterExactEmail", keyboard: Keyboard.Email);
            var date = new DatePicker { Date = LocalDate(Now, gym.TimeZoneId).ToDateTime(TimeOnly.MinValue) };
            SemanticProperties.SetDescription(date, Texts.Get("MembershipStartsOn"));
            var (discount, discountField) = MembershipToggle("MembershipDiscountConfirmed", false);
            var fields = Ui.Stack(MembershipField("MembershipMemberEmail", email), MembershipField("MembershipStartsOn", date));
            if (product.Discounted) fields.Add(discountField);
            return Ui.Stack(MembershipName(product.Name, 27), Ui.Card(fields), UI.Button("IssueMembership", async () =>
            {
                if (date.Date is not { } start) return;
                var request = new MembershipIssue(submitted?.OperationId ?? Guid.NewGuid(), product.Id,
                    email.Text?.Trim() ?? "", DateOnly.FromDateTime(start), discount.IsChecked);
                if (submitted is not null && request != submitted)
                    request = request with { OperationId = Guid.NewGuid() };
                submitted = request;
                await memberships.IssueMembershipAsync(gym.Id, request);
                await UI.NoticeAsync("IssueMembership", "MembershipIssued");
                await BackAsync();
            }, true));
        });
    }

    private FeaturePage EntryAreaNamesPage(Gym gym) => Page("EntryAreaNames", async ct =>
    {
        var names = await memberships.GetEntryAreasAsync(gym.Id, ct);
        var fields = Ui.Stack(Ui.Label("EntryAreaNames", 28, true));
        var rows = names.Select((name, index) => (name.Area, Input: Ui.Entry($"{Texts.Get("EntryArea")} {index + 1}", name.Name))).ToArray();
        foreach (var (row, index) in rows.Select((row, index) => (row, index)))
        {
            row.Input.MaxLength = 80;
            fields.Add(MembershipField($"{Texts.Get("EntryArea")} {index + 1}", row.Input));
        }
        fields.Add(UI.Button("Save", async () =>
        {
            await memberships.SaveEntryAreasAsync(gym.Id, rows.Select(row => new GymEntryArea(row.Area, row.Input.Text?.Trim() ?? "")).ToArray());
            await BackAsync();
        }, true));
        return fields;
    });

    private FeaturePage PartnerEntriesPage(Gym gym) => Page("PartnerEntries", async ct =>
    {
        var offers = await memberships.GetEntryPartnersAsync(gym.Id, ct);
        var stack = Ui.Stack(Ui.Label("PartnerEntries", 28, true));
        foreach (var partner in Enum.GetValues<EntryPartner>())
        {
            var offer = offers.FirstOrDefault(item => item.Partner == partner);
            if (offer is null && (gym.Permissions & Permission.Admin) == 0) continue;
            var card = Ui.Stack(Ui.Label(partner.ToString(), 20, true));
            if (offer is not null)
                card.Add(UI.Button("RecordPartnerEntry", () => PushAsync(RecordPartnerEntryPage(gym, offer)), true));
            else
                card.Add(Ui.Label("EntryPartnerNotConfigured", muted: true));
            if ((gym.Permissions & Permission.Admin) != 0)
                card.Add(UI.TextButton("PartnerEntrySettings", () => PushAsync(PartnerSettingsPage(gym, partner))));
            stack.Add(Ui.Card(card));
        }
        if (stack.Children.Count == 1) stack.Add(Ui.Label("NoActiveEntryPartners", muted: true));
        return stack;
    });

    private FeaturePage PartnerSettingsPage(Gym gym, EntryPartner partner) => Page("PartnerEntrySettings", async ct =>
    {
        var settings = await memberships.GetEntryPartnerSettingsAsync(gym.Id, partner, ct);
        var names = await memberships.GetEntryAreasAsync(gym.Id, ct);
        var venue = Ui.Entry("PartnerVenueReference", settings?.VenueReference);
        venue.MaxLength = 120;
        var allowedFormats = partner == EntryPartner.UpBalansea
            ? new[] { PartnerProofFormat.OfficialApp }
            : new[] { PartnerProofFormat.OfficialApp, PartnerProofFormat.PhysicalCard, PartnerProofFormat.OfficialApp | PartnerProofFormat.PhysicalCard };
        var format = Ui.Picker("PartnerProofFormat", allowedFormats, PartnerFormatName,
            Math.Max(0, Array.IndexOf(allowedFormats, settings?.Formats ?? PartnerProofFormat.OfficialApp)));
        var (areas, readAreas) = MembershipAreaSelection(names, settings?.Areas ?? EntryArea.Fitness);
        var (enabled, enabledField) = MembershipToggle("PartnerEnabled", settings?.Enabled == true);
        var fields = Ui.Stack(MembershipField("PartnerVenueReference", venue), MembershipField("PartnerProofFormat", format), areas, enabledField);
        return Ui.Stack(Ui.Label(partner.ToString(), 28, true), Ui.Card(fields), UI.Button("Save", async () =>
        {
            var request = new EntryPartnerSettings(venue.Text?.Trim() ?? "", readAreas(), allowedFormats[format.SelectedIndex], enabled.IsChecked);
            await memberships.SaveEntryPartnerAsync(gym.Id, partner, request);
            await BackAsync();
        }, true));
    });

    private FeaturePage RecordPartnerEntryPage(Gym gym, EntryPartnerOffer offer)
    {
        PartnerEntryConfirmation? submitted = null;
        return Page("RecordPartnerEntry", async ct =>
        {
            var names = (await memberships.GetEntryAreasAsync(gym.Id, ct)).Where(item => MembershipRules.Covers(offer.Areas, item.Area)).ToArray();
            var area = Ui.Picker("EntryArea", names, item => item.Name, selected: 0);
            var formats = new[] { PartnerProofFormat.OfficialApp, PartnerProofFormat.PhysicalCard }
                .Where(format => offer.Formats.HasFlag(format)).ToArray();
            var proof = Ui.Picker("PartnerProofFormat", formats, PartnerFormatName, selected: 0);
            var email = Ui.Entry("EnterExactEmail", keyboard: Keyboard.Email);
            var receipt = Ui.Entry("PartnerReceiptReference");
            receipt.MaxLength = 128;
            var (confirmed, confirmedField) = MembershipToggle("PartnerEvidenceConfirmed", false);
            var fields = Ui.Stack(MembershipField("MembershipMemberEmail", email), MembershipField("EntryArea", area),
                MembershipField("PartnerProofFormat", proof), MembershipField("PartnerReceiptReference", receipt), confirmedField);
            return Ui.Stack(Ui.Label(offer.Partner.ToString(), 28, true), Ui.Card(fields), UI.Button("RecordPartnerEntry", async () =>
            {
                Rules.Require(confirmed.IsChecked, ErrorCode.Validation, "PartnerConfirmationRequired");
                var request = new PartnerEntryConfirmation(submitted?.OperationId ?? Guid.NewGuid(), email.Text?.Trim() ?? "",
                    offer.Partner, names[area.SelectedIndex].Area, formats[proof.SelectedIndex], receipt.Text?.Trim());
                if (submitted is not null && request != submitted)
                    request = request with { OperationId = Guid.NewGuid() };
                submitted = request;
                await visits.ConfirmPartnerEntryAsync(gym.Id, request);
                await UI.NoticeAsync("PartnerEntries", "PartnerEntryRecorded");
                await BackAsync();
            }, true));
        });
    }

    private static VerticalStackLayout MembershipField(string title, View input)
    {
        var stack = Ui.Stack(Ui.Label(title, 14, muted: true), input);
        stack.Spacing = 3;
        return stack;
    }

    private static Label MembershipName(string name, double size)
    {
        var label = Ui.Label("", size, true);
        label.Text = name;
        return label;
    }

    private static (CheckBox Check, View Field) MembershipToggle(string label, bool selected, bool localize = true)
    {
        var check = new CheckBox { IsChecked = selected };
        var caption = Ui.Label("", 15);
        caption.Text = localize ? Texts.Get(label) : label;
        SemanticProperties.SetDescription(check, caption.Text);
        caption.VerticalOptions = LayoutOptions.Center;
        var field = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        field.Add(check);
        field.Add(caption, 1);
        return (check, field);
    }

    private static (View Fields, Func<EntryArea> Read) MembershipAreaSelection(GymEntryArea[] names, EntryArea selected)
    {
        var stack = Ui.Stack(Ui.Label("MembershipAreas", 15, true));
        stack.Spacing = 0;
        var checks = names.Select(area => (area.Area, Toggle: MembershipToggle(area.Name, selected.HasFlag(area.Area), localize: false))).ToArray();
        foreach (var entry in checks) stack.Add(entry.Toggle.Field);
        return (stack, () => checks.Where(entry => entry.Toggle.Check.IsChecked)
            .Aggregate(EntryArea.None, (areas, entry) => areas | entry.Area));
    }

    private static int ReadMembershipPrice(string? text)
    {
        var parsed = decimal.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value);
        Rules.Require(parsed && value >= 0 && value <= int.MaxValue / 100m && value * 100m == decimal.Truncate(value * 100m),
            ErrorCode.Validation, "InvalidMembershipPrice");
        return decimal.ToInt32(value * 100m);
    }

    private static string PartnerFormatName(PartnerProofFormat format) => Texts.Get(format switch
    {
        PartnerProofFormat.OfficialApp => "PartnerFormatApp",
        PartnerProofFormat.PhysicalCard => "PartnerFormatCard",
        _ => "PartnerFormatBoth"
    });
}
