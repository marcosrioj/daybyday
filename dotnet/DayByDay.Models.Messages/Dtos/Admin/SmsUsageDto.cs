namespace DayByDay.Models.Messages.Dtos.Admin;

// One kind of cost in one month. Units are segments for messages, verifications or numbers. ActualMicros is the part the
// provider confirmed, and EstimatedMicros the part that is still an estimate.
public sealed record SmsUsageDto(
    string Month,
    string Provider,
    string Category,
    string Currency,
    long Units,
    long EstimatedMicros,
    long ActualMicros
);
