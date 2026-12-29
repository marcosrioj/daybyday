using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Common.Persistence.Encryption;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsDelivery;

// Each request to the provider and each status that it reported, in the order they arrived here.
internal sealed class GetSmsDeliveryQueryHandler(SmsStore store)
    : IRequestHandler<GetSmsDeliveryQuery, SmsDeliveryDto>
{
    public async Task<SmsDeliveryDto> Handle(GetSmsDeliveryQuery query, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        var message = await db
            .Messages.Where(row => row.Id == query.MessageId)
            .Select(row => new
            {
                row.Id,
                row.State,
                row.Reason,
            })
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("sms_message_missing", 404);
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
            order == null ? null : PhoneRules.Mask(key.OpenRecipient(order.Id, order.Recipient)),
            order?.NotBeforeUtc,
            order?.ExpiresUtc,
            [
                .. attempts.Select(attempt => new SmsAttemptDto(
                    attempt.Status,
                    attempt.ErrorCode,
                    attempt.Conflicted,
                    attempt.CreatedUtc,
                    [
                        .. transitions
                            .Where(row => row.AttemptId == attempt.Id)
                            .Select(row => new SmsTransitionDto(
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
