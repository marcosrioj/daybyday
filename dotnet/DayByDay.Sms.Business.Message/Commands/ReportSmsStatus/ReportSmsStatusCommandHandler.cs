using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Commands.RecordSmsReport;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Sms.Business.Message.Commands.ReportSmsStatus;

// The provider reports the status of an attempt. The random reference in the address, inside the signature, names the
// attempt, and the attempt names the user. A status of a message that is gone, for example with its account, is answered
// without work, so that the provider does not repeat it.
internal sealed class ReportSmsStatusCommandHandler(
    ISmsSignals signals,
    IDbContextFactory<SmsDbContext> factory,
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
        acting.Source = SmsHistory.Source;
        return await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send(new RecordSmsReportCommand(attempt.Id, report, TransitionEntry.Callback), ct);
    }
}
