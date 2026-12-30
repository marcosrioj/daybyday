namespace DayByDay.Models.Messages.Dtos.Admin;

// One requirement of live use. Summary says what it is and never carries a value of the host.
public sealed record SmsCheckDto(string Code, bool Ready, string Summary);
