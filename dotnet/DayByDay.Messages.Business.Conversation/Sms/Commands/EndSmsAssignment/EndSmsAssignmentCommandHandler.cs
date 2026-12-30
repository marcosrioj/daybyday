using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Recording;
using DayByDay.Messages.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.EndSmsAssignment;

// Takes a number from its user. Every route of that user ends, and the number waits before anyone else can get it. False
// when nobody had it.
internal sealed class EndSmsAssignmentCommandHandler(
    IDbContextFactory<MessagesDbContext> factory,
    SmsRoutes routes,
    SmsAudit audit
) : IRequestHandler<EndSmsAssignmentCommand, bool>
{
    public async Task<bool> Handle(EndSmsAssignmentCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var service = await db
            .Lines.Where(row => row.Id == command.LineId)
            .Select(row => row.ServiceSid)
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("sms_line_missing", 404);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockService(service, ct);
        var assignment = await db
            .Assignments.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.LineId == command.LineId && row.EndedUtc == null, ct);
        if (assignment == null)
        {
            return false;
        }
        db.UserScope = assignment.UserId;
        await routes.Release(db, assignment, ct);
        await transaction.CommitAsync(ct);
        await audit.Record(
            "sms_line_release",
            command.LineId,
            new FieldChange("Assignment", "Active", "Ended"),
            new FieldChange("Generation", $"{assignment.Generation}", $"{assignment.Generation + 1}")
        );
        return true;
    }
}
