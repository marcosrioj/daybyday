using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;

internal sealed class RecordChangesCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<RecordChangesCommand>
{
    public async Task Handle(RecordChangesCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = user.UserId;
        var now = clock.GetUtcNow();
        foreach (var batch in command.Targets.Chunk(100))
        {
            db.Activity.AddRange(
                batch.Select(target => new ActivityEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = db.UserScope,
                    Source = command.ViaApi ? "api" : "web",
                    Action = command.Action,
                    Status = "succeeded",
                    Target = target,
                    Detail = "",
                    Outcome = command.Action switch
                    {
                        "task_create" => "Google task created.",
                        "event_create" => "Google event created.",
                        "question_create" => "Question created.",
                        "task_list_create" => "Task list created.",
                        "mail_send" => "Email sent.",
                        _ => command.Count == 1 ? "1 field changed." : $"{command.Count} fields changed.",
                    },
                    ChangesJson = command.ChangesJson,
                    StartedUtc = now,
                    FinishedUtc = now,
                })
            );
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}
