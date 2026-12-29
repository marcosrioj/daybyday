using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Sms.Business.Message.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.ReviewSmsMessage;

// The owner read a message that belongs to no conversation. It leaves the review list and stays saved for its time.
internal sealed class ReviewSmsMessageCommandHandler(SmsStore store)
    : IRequestHandler<ReviewSmsMessageCommand, bool>
{
    public async Task<bool> Handle(ReviewSmsMessageCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        return
            await db
                .Messages.Where(row => row.Id == command.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.NeedsReview, false), ct) == 1
            ? true
            : throw new ApiErrorException("sms_message_missing", 404);
    }
}
