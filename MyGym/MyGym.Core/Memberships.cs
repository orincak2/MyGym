namespace MyGym.Core;

[Flags]
public enum EntryArea
{
    None = 0, Fitness = 1, Hyrox = 2, CrossFit = 4, FightZone = 8, RecoveryRoom = 16,
    All = Fitness | Hyrox | CrossFit | FightZone | RecoveryRoom
}

public enum MembershipStatus { Active, Scheduled, Expired, Exhausted, Disabled, PartnerVerificationRequired }
public enum MembershipTermUnit { Days, Months }

public sealed record GymEntryArea(EntryArea Area, string Name);

public sealed record MembershipProduct(Guid Id, Guid GymId, string Code, string Name, EntitlementKind Kind,
    EntryArea Areas, int PriceCents, int Duration, MembershipTermUnit TermUnit, int? Entries, bool Discounted, bool Enabled);

public sealed record MembershipIssue(Guid OperationId, Guid ProductId, string Email, DateOnly StartsOn,
    bool DiscountEligibilityConfirmed = false);

public enum EntryPartner { MultiSport = 1, UpBalansea = 2 }

[Flags]
public enum PartnerProofFormat { None = 0, OfficialApp = 1, PhysicalCard = 2 }

public sealed record EntryPartnerOffer(EntryPartner Partner, EntryArea Areas, PartnerProofFormat Formats);

public sealed record EntryPartnerSettings(string VenueReference, EntryArea Areas, PartnerProofFormat Formats, bool Enabled);

public sealed record EntryConfirmation(Guid OperationId, EntryArea Area);

public sealed record PartnerEntryConfirmation(Guid OperationId, string Email, EntryPartner Partner, EntryArea Area,
    PartnerProofFormat Format, string? ReceiptReference);

public sealed record PartnerDemoEntry(Guid OperationId, EntryPartner Partner, EntryArea Area);

public sealed record VisitExitPass(Guid Id, Guid VisitId, DateTimeOffset ExpiresAt, string Payload);
