using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Recording;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Business.Session.Users.Abstractions;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.AssignSmsLine;

// Gives a number to one user, or suspends the number for them. A number has one user and a user has one number. DayByDay
// never moves a number by itself, and one that had a user waits out its quarantine.
internal sealed class AssignSmsLineCommandHandler(
    IDbContextFactory<MessagesDbContext> factory,
    IUserDirectory users,
    SmsAudit audit,
    TimeProvider clock
) : IRequestHandler<AssignSmsLineCommand, bool>
{
    public async Task<bool> Handle(AssignSmsLineCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var profile = await users.Find(request.UserId, ct)
            ?? throw new ApiErrorException("sms_user_missing", 404);
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = request.UserId;
        var service = await db
            .Lines.Where(row => row.Id == command.LineId)
            .Select(row => row.ServiceSid)
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("sms_line_missing", 404);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockService(service, ct);
        var line = await db.Lines.AsNoTracking().SingleAsync(row => row.Id == command.LineId, ct);
        var open = await db
            .Assignments.IgnoreQueryFilters()
            .SingleOrDefaultAsync(row => row.LineId == line.Id && row.EndedUtc == null, ct);
        if (open != null && open.UserId != request.UserId)
        {
            throw new ApiErrorException("sms_line_assigned", 409);
        }
        var before =
            open == null ? null
            : open.SuspendedUtc == null ? "Active"
            : "Suspended";
        if (open != null)
        {
            open.SuspendedUtc = request.Suspended ? open.SuspendedUtc ?? now : null;
        }
        else
        {
            if (line.Status != LineEntry.Active)
            {
                throw new ApiErrorException("sms_line_not_active", 409);
            }
            if (line.QuarantineUntilUtc > now)
            {
                throw new ApiErrorException("sms_line_quarantined", 409)
                {
                    Details = new Dictionary<string, object?> { ["untilUtc"] = line.QuarantineUntilUtc },
                };
            }
            if (await db.Assignments.AnyAsync(row => row.EndedUtc == null, ct))
            {
                throw new ApiErrorException("sms_user_has_number", 409);
            }
            db.Assignments.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = request.UserId,
                    LineId = line.Id,
                    Generation = line.Generation,
                    SuspendedUtc = request.Suspended ? now : null,
                    CreatedUtc = now,
                }
            );
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await audit.Record(
            "sms_line_assign",
            line.Id,
            new FieldChange("User", before == null ? null : profile.Email, profile.Email),
            new FieldChange("Assignment", before, request.Suspended ? "Suspended" : "Active")
        );
        return true;
    }
}
