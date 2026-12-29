using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Projections;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsThread;

// The newest messages of one conversation. Reading it does not mark it as read: the page and the assistant say so.
internal sealed class GetSmsThreadQueryHandler(
    SmsStore store,
    SmsThreads threads,
    SmsComposer composer,
    SmsViews views
) : IRequestHandler<GetSmsThreadQuery, SmsThreadDto>
{
    public async Task<SmsThreadDto> Handle(GetSmsThreadQuery query, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        var thread = await db.Conversations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == query.Id, ct)
            ?? throw new ApiErrorException("sms_conversation_missing", 404);
        var rows = await db
            .Messages.AsNoTracking()
            .Where(row => row.ConversationId == thread.Id)
            .OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Take(SmsLimits.MaxMessages + 1)
            .ToArrayAsync(ct);
        var newest = rows.Take(SmsLimits.MaxMessages).Reverse().ToArray();
        return new(
            (await views.Threads(db, key, [thread], ct))[0],
            await views.Messages(db, key, newest, ct),
            rows.Length > newest.Length,
            await views.Number(db, key, thread, ct),
            await Problem(db, key, thread, ct),
            thread.ExpiresUtc
        );
    }

    // Why the owner cannot write in it now, or null.
    private async Task<string?> Problem(
        SmsDbContext db,
        UserKey key,
        ConversationEntry thread,
        CancellationToken ct
    )
    {
        if (thread.Kind != ConversationEntry.Guest)
        {
            return "own_conversation";
        }
        if (thread.State != ConversationEntry.Open)
        {
            return "closed";
        }
        var item = await threads.About(db, thread, ct);
        if (item == null && thread.ItemKind != null)
        {
            return "item_removed";
        }
        var participant = await db.Participants.SingleOrDefaultAsync(
            row => row.Id == thread.ParticipantId && row.RemovedUtc == null,
            ct
        );
        return participant == null
            ? "participant_removed"
            : (await composer.Open(db, key, item, participant, thread, "", false, "", ct)).Problem;
    }
}
