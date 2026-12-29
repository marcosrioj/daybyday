namespace DayByDay.Models.Sms.Dtos.Sms;

// Read marks every message of the conversation as read here. Closed ends the conversation. A field that is left out stays
// as it is.
public sealed record SmsThreadChangeRequestDto(bool? Read = null, bool? Closed = null, bool? Reviewed = null);
