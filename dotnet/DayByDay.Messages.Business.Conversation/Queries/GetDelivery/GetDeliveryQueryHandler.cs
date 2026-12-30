using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetDelivery;

// Each request to the provider and each status that it reported, in the order they arrived here.
internal sealed class GetDeliveryQueryHandler(MessageStore store, MessageRights rights)
    : IRequestHandler<GetDeliveryQuery, MessageDeliveryDto>
{
    public async Task<MessageDeliveryDto> Handle(GetDeliveryQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var message = await db
            .Messages.Where(row => row.Id == query.MessageId)
            .Select(row => new
            {
                row.Id,
                row.Channel,
                row.State,
                row.Reason,
            })
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("message_missing", 404);
        rights.Require(message.Channel, MessageRights.Read);
        var key = await store.Key(ct);
        var order = await db.Dispatches.AsNoTracking().SingleOrDefaultAsync(row => row.Id == message.Id, ct);
        var attempts = await db
            .Attempts.AsNoTracking()
            .Where(row => row.DispatchId == message.Id)
            .OrderBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        var ids = attempts.Select(row => row.Id).ToArray();
        var transitions = await db
            .Transitions.AsNoTracking()
            .Where(row => ids.Contains(row.AttemptId))
            .OrderBy(row => row.TimeUtc)
            .ThenBy(row => row.Id)
            .ToArrayAsync(ct);
        return new(
            message.Id,
            message.State,
            message.Reason,
            // An email says itself where it goes.
            order is null or { Recipient: "" }
                ? null
                : PhoneRules.Mask(key.OpenRecipient(order.Id, order.Recipient)),
            order?.NotBeforeUtc,
            order?.ExpiresUtc,
            [
                .. attempts.Select(attempt => new MessageAttemptDto(
                    attempt.Status,
                    attempt.ErrorCode,
                    attempt.Conflicted,
                    attempt.CreatedUtc,
                    [
                        .. transitions
                            .Where(row => row.AttemptId == attempt.Id)
                            .Select(row => new MessageTransitionDto(
                                row.Status,
                                row.Source,
                                row.ErrorCode,
                                row.TimeUtc
                            )),
                    ]
                )),
            ]
        );
    }
}
