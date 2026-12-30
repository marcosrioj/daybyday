namespace DayByDay.Models.Messages.Dtos.Email;

// Copying the earlier mail of a mailbox. State is waiting, running, done, cancelled or failed, and Phase says what it copies
// now: messages, drafts, or records for finding the emails that tasks and events came from. Found counts what the mailbox
// listed, Saved what is new here, Known what was here, Skipped what a rule leaves out, and Missing what the mailbox no longer
// has. Linked counts the tasks and events that found their email. Error is the code of what stopped it last, or null.
public sealed record MailboxImportDto(
    Guid Id,
    string State,
    string Phase,
    DateTimeOffset SinceUtc,
    int Found,
    int Saved,
    int Known,
    int Skipped,
    int Missing,
    int Linked,
    int Failures,
    string? Error,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? FinishedUtc
);
