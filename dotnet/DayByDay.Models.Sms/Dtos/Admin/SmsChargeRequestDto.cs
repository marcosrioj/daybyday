namespace DayByDay.Models.Sms.Dtos.Admin;

// A cost from the provider's invoice that no message reports: number, registration, verification or carrier. It replaces
// the estimate of that month. Month is YYYY-MM.
public sealed record SmsChargeRequestDto(string Month, string Category, string Currency, long AmountMicros);
