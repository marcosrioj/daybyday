namespace DayByDay.Models.Messages.Dtos.Admin;

// One service number. Generation grows each time the number leaves a user.
public sealed record SmsLineDto(
    Guid Id,
    string Provider,
    string Label,
    string MaskedNumber,
    string Status,
    int Generation,
    string Registration,
    string RegistrationReference,
    DateTimeOffset? RegistrationCheckedUtc,
    bool OptOutReady,
    DateTimeOffset? OptOutCheckedUtc,
    DateTimeOffset? QuarantineUntilUtc,
    DateTimeOffset? LastInboundUtc,
    DateTimeOffset? LastStatusUtc,
    SmsAssignmentDto? Assignment,
    int Version
);
