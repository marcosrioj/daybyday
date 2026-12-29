namespace DayByDay.Sms.Common.Persistence.Entities;

// A service number that an admin set up by hand at the provider. Generation grows when the number leaves a user, so what
// belonged to the earlier user never matches the next one.
public sealed class LineEntry
{
    public const string Twilio = "twilio";
    public const string Simulated = "simulated";

    public const string Active = "active";
    public const string Suspended = "suspended";
    public const string Retired = "retired";

    public const string Unverified = "unverified";
    public const string PendingRegistration = "pending";
    public const string Approved = "approved";
    public const string NotRequired = "not_required";
    public const string Rejected = "rejected";

    public Guid Id { get; init; }
    public required string Provider { get; init; }
    public required string Label { get; set; }
    public required string Phone { get; init; }
    public required string PhoneSid { get; init; }

    // The messaging service. Opting out of one of its numbers opts out of all of them.
    public required string ServiceSid { get; init; }
    public required string Country { get; init; }
    public required string Status { get; set; }
    public int Generation { get; set; }
    public DateTimeOffset? QuarantineUntilUtc { get; set; }
    public required string Registration { get; set; }
    public required string RegistrationReference { get; set; }
    public DateTimeOffset? RegistrationCheckedUtc { get; set; }
    public bool OptOutReady { get; set; }
    public DateTimeOffset? OptOutCheckedUtc { get; set; }
    public DateTimeOffset? LastInboundUtc { get; set; }
    public DateTimeOffset? LastStatusUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
