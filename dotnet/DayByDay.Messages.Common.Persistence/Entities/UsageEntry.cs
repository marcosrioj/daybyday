namespace DayByDay.Messages.Common.Persistence.Entities;

// What one kind of use cost on one day, in millionths of the currency. It names no user. Settled is the part of the estimate
// whose real price is known, so that Actual replaces it.
public sealed class UsageEntry
{
    public const string Outbound = "outbound";
    public const string Carrier = "carrier";
    public const string Inbound = "inbound";
    public const string Number = "number";
    public const string Verification = "verification";
    public const string Registration = "registration";

    public DateOnly Day { get; init; }
    public required string Provider { get; init; }
    public required string Category { get; init; }
    public required string Currency { get; init; }
    public long Units { get; set; }
    public long EstimatedMicros { get; set; }
    public long SettledMicros { get; set; }
    public long ActualMicros { get; set; }
}
