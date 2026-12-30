using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Projections;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.ListSmsConsents;

// Every record of consent of one participant, newest first, also those for an earlier number.
internal sealed class ListSmsConsentsQueryHandler(SmsStore store)
    : IRequestHandler<ListSmsConsentsQuery, SmsConsentDto[]>
{
    private const int MaxRecords = 100;

    public async Task<SmsConsentDto[]> Handle(ListSmsConsentsQuery query, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        if (
            !await db.Participants.AnyAsync(
                row =>
                    row.Id == query.ParticipantId
                    && row.Channel == MessageChannels.Sms
                    && row.RemovedUtc == null,
                ct
            )
        )
        {
            throw new ApiErrorException("message_participant_missing", 404);
        }
        var rows = await db
            .Consents.AsNoTracking()
            .Where(row => row.ParticipantId == query.ParticipantId)
            .OrderByDescending(row => row.RecordedUtc)
            .ThenByDescending(row => row.Id)
            .Take(MaxRecords)
            .ToArrayAsync(ct);
        return [.. rows.Select(row => SmsViews.Consent(key, row))];
    }
}
