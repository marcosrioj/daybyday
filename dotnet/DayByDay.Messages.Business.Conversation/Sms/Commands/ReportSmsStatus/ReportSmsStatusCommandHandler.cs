using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsReport;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ReportSmsStatus;

// The provider reports the status of an attempt. The random reference in the address, inside the signature, names the
// attempt, and the attempt names the user. A status of a message that is gone, for example with its account, is answered
// without work, so that the provider does not repeat it.
internal sealed class ReportSmsStatusCommandHandler(
    ISmsSignals signals,
    IDbContextFactory<MessagesDbContext> factory,
    IServiceScopeFactory scopes,
    IUserWork work
) : IRequestHandler<ReportSmsStatusCommand, bool>
{
    public async Task<bool> Handle(ReportSmsStatusCommand command, CancellationToken ct)
    {
        var (account, report) = signals.ReadStatus(command.Callback);
        var reference = command.Callback.Reference;
        await using var db = await factory.CreateDbContextAsync(ct);
        var attempt = await db
            .Attempts.IgnoreQueryFilters()
            .Where(row =>
                row.Reference == reference && row.Provider == LineEntry.Twilio && row.Account == account
            )
            .Select(row => new { row.Id, row.UserId })
            .SingleOrDefaultAsync(ct);
        if (attempt == null)
        {
            return false;
        }
        // Busy during a restore of this user. The provider does not repeat a status, and the next check finds it.
        using var lease = work.Enter(attempt.UserId);
        using var scope = scopes.CreateScope();
        var acting = scope.ServiceProvider.GetRequiredService<ActingUser>();
        acting.Id = attempt.UserId;
        acting.Source = MessageHistory.Source;
        return await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send(new RecordSmsReportCommand(attempt.Id, report, TransitionEntry.Callback), ct);
    }
}
