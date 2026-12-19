using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;

internal sealed class RecordChangesCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    TimeProvider clock
) : IRequestHandler<RecordChangesCommand>
{
    public async Task Handle(RecordChangesCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow();
        db.Activity.Add(
            new ActivityEntry
            {
                Id = Guid.NewGuid(),
                Source = command.ViaApi ? "api" : "web",
                Action = command.Action,
                Status = "succeeded",
                Target = command.Target,
                Detail = "",
                Outcome = command.Action switch
                {
                    "task_create" => "Google task created.",
                    "event_create" => "Google event created.",
                    "mail_send" => "Email sent.",
                    _ => command.Count == 1 ? "1 field changed." : $"{command.Count} fields changed.",
                },
                ChangesJson = command.ChangesJson,
                StartedUtc = now,
                FinishedUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
    }
}
