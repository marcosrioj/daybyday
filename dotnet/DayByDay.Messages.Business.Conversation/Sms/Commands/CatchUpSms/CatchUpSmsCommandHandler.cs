using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Sms.Commands.AcceptSms;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CatchUpSms;

// Reads the provider's list from the last complete look, a little earlier so that nothing falls between two looks. A
// message that is here already counts once.
internal sealed class CatchUpSmsCommandHandler(
    IDbContextFactory<MessagesDbContext> factory,
    SmsProviders providers,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<CatchUpSmsCommand, bool>
{
    private static readonly TimeSpan Overlap = TimeSpan.FromMinutes(15);

    public async Task<bool> Handle(CatchUpSmsCommand command, CancellationToken ct)
    {
        var provider = providers.Current ?? throw new ApiErrorException("sms_disabled", 409);
        var started = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var since = await db.Installations.Select(row => row.InboundCheckedUtc).SingleAsync(ct) - Overlap;
        var numbers = await db
            .Lines.Where(row => row.Provider == provider.Name && row.Status != LineEntry.Retired)
            .OrderBy(row => row.Phone)
            .Select(row => row.Phone)
            .ToArrayAsync(ct);
        foreach (var number in numbers)
        {
            foreach (var message in await provider.Received(number, since))
            {
                await sender.Send(new AcceptSmsCommand(message), ct);
            }
        }
        await db.Installations.ExecuteUpdateAsync(
            set =>
                set.SetProperty(row => row.InboundCheckedUtc, started)
                    .SetProperty(row => row.UpdatedUtc, started),
            ct
        );
        return true;
    }
}
