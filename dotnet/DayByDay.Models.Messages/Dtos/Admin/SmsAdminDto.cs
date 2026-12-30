namespace DayByDay.Models.Messages.Dtos.Admin;

// Everything the Admin page shows about text messages. It carries no credential, no text and no participant.
public sealed record SmsAdminDto(
    string Mode,
    bool Stopped,
    bool Held,
    SmsCheckDto[] Checks,
    SmsEndpointsDto Endpoints,
    SmsLineDto[] Lines,
    SmsBacklogDto Backlog,
    SmsErrorDto[] Errors,
    SmsSpendingDto Spending,
    SmsUsageDto[] Usage
);
