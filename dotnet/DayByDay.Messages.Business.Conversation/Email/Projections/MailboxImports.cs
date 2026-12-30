using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Messages.Business.Conversation.Email.Projections;

internal static class MailboxImports
{
    public static MailboxImportDto Of(ImportEntry row) =>
        new(
            row.Id,
            row.State,
            row.Phase,
            row.SinceUtc,
            row.Found,
            row.Saved,
            row.Known,
            row.Skipped,
            row.Missing,
            row.Linked,
            row.Failures,
            row.Error,
            row.CreatedUtc,
            row.FinishedUtc
        );
}
