namespace DayByDay.Models.Sms.Dtos.Sms;

// One request to the provider. Conflicted says that the provider reported two different ends.
public sealed record SmsAttemptDto(
    string State,
    int? ErrorCode,
    bool Conflicted,
    DateTimeOffset CreatedUtc,
    SmsTransitionDto[] Transitions
);
