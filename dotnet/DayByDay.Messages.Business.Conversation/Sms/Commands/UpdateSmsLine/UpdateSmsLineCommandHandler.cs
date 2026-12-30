using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Recording;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.UpdateSmsLine;

// Suspends a number, or records what the admin checked at the provider: its registration and its opt-out answers. The
// number itself never changes, because another number is another sender.
internal sealed class UpdateSmsLineCommandHandler(
    IDbContextFactory<MessagesDbContext> factory,
    SmsAudit audit,
    TimeProvider clock
) : IRequestHandler<UpdateSmsLineCommand, bool>
{
    public async Task<bool> Handle(UpdateSmsLineCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var label = LineRules.Label(request.Label);
        var status = LineRules.Status(request.Status);
        var registration = LineRules.Registration(request.Registration);
        var reference = LineRules.Reference(request.RegistrationReference);
        if (LineRules.Settled(registration) && reference.Length == 0)
        {
            throw LineRules.Rejected("registrationReference", "Say where the evidence of this is.");
        }
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Lines.SingleOrDefaultAsync(row => row.Id == command.Id, ct)
            ?? throw new ApiErrorException("sms_line_missing", 404);
        if (row.Version != request.Version)
        {
            throw ApiErrorException.Conflict;
        }
        if (row.Status == LineEntry.Retired && status != LineEntry.Retired)
        {
            throw LineRules.Rejected("status", "A retired number stays retired.");
        }
        if (
            status == LineEntry.Retired
            && await db
                .Assignments.IgnoreQueryFilters()
                .AnyAsync(item => item.LineId == row.Id && item.EndedUtc == null, ct)
        )
        {
            throw new ApiErrorException("sms_line_assigned", 409);
        }
        FieldChange[] changes =
        [
            new("Label", row.Label, label),
            new("Status", row.Status, status),
            new("Registration", row.Registration, registration),
            new("Evidence of the registration", row.RegistrationReference, reference),
            new("Opt-out answers checked", YesNo(row.OptOutReady), YesNo(request.OptOutReady)),
        ];
        if (row.Registration != registration || row.RegistrationReference != reference)
        {
            row.RegistrationCheckedUtc = now;
        }
        if (row.OptOutReady != request.OptOutReady)
        {
            row.OptOutCheckedUtc = now;
        }
        row.Label = label;
        row.Status = status;
        row.Registration = registration;
        row.RegistrationReference = reference;
        row.OptOutReady = request.OptOutReady;
        row.Version++;
        row.UpdatedUtc = now;
        await db.SaveChangesAsync(ct);
        await audit.Record("sms_line_update", row.Id, changes);
        return true;
    }

    private static string YesNo(bool value) => value ? "Yes" : "No";
}
