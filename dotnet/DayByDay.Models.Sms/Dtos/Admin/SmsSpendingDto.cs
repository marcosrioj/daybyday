namespace DayByDay.Models.Sms.Dtos.Admin;

// What this month cost so far against its limit, in millionths of Currency. Estimates count until the provider's price is
// known.
public sealed record SmsSpendingDto(string Currency, long LimitMicros, long SpentMicros, bool Exhausted);
