using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// Writes down what each step of a message came to and who decided it, so that the user can see why something happened or did
// not. It is also what keeps a step that costs something from happening twice.
internal sealed class Outcomes(TimeProvider clock)
{
    // Saved until sorting finishes, so a restart cannot lose or duplicate a pending phone notice.
    public const string PendingNotice = "pending_notice";

    // A step that happens next. It waits in the database, so it is not lost when the process stops. The caller saves.
    public async Task Wait(
        MessagesDbContext db,
        MessageEntry message,
        string stage,
        CancellationToken ct,
        bool announce = false
    )
    {
        var row = await Row(db, message, stage, OutcomeEntry.Rule, ct);
        row.Status = MessageResults.Waiting;
        row.Reason = announce ? PendingNotice : null;
        row.FinishedUtc = null;
    }

    // Says that OpenAI is about to be asked, and saves it at once. False when somebody asked before, whether or not the
    // answer was saved: it may have cost something, so nobody asks again.
    public async Task<bool> Begin(
        MessagesDbContext db,
        MessageEntry message,
        string stage,
        string prompt,
        CancellationToken ct
    )
    {
        if (
            await db
                .Outcomes.Where(row =>
                    row.MessageId == message.Id && row.Stage == stage && row.Status == MessageResults.Waiting
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.Status, MessageResults.Started)
                            .SetProperty(row => row.Actor, OutcomeEntry.Ai)
                            .SetProperty(row => row.Prompt, prompt),
                    ct
                ) == 1
        )
        {
            return true;
        }
        if (await db.Outcomes.AnyAsync(row => row.MessageId == message.Id && row.Stage == stage, ct))
        {
            return false;
        }
        var row = await Row(db, message, stage, OutcomeEntry.Ai, ct);
        row.Prompt = prompt;
        await db.SaveChangesAsync(ct);
        return true;
    }

    // The caller saves. The version of the instructions stays with the outcome of a step that OpenAI took part in.
    public async Task<bool> Set(
        MessagesDbContext db,
        MessageEntry message,
        string stage,
        string status,
        string actor,
        string? reason,
        PlannerItem? item,
        CancellationToken ct
    )
    {
        var row = await Row(db, message, stage, actor, ct);
        var announce = row.Reason == PendingNotice;
        row.Status = status;
        row.Actor = actor;
        row.Agent = null;
        row.Reason = reason;
        row.ItemKind = item?.Kind;
        row.ItemId = item?.Id;
        row.FinishedUtc = clock.GetUtcNow();
        return announce;
    }

    private async Task<OutcomeEntry> Row(
        MessagesDbContext db,
        MessageEntry message,
        string stage,
        string actor,
        CancellationToken ct
    )
    {
        var row = db.Outcomes.Local.SingleOrDefault(row => row.MessageId == message.Id && row.Stage == stage)
            ?? await db.Outcomes.SingleOrDefaultAsync(
                row => row.MessageId == message.Id && row.Stage == stage,
                ct
            );
        if (row == null)
        {
            row = new()
            {
                MessageId = message.Id,
                Stage = stage,
                UserId = db.UserScope,
                Status = MessageResults.Started,
                Actor = actor,
                StartedUtc = clock.GetUtcNow(),
            };
            db.Outcomes.Add(row);
        }
        return row;
    }
}
