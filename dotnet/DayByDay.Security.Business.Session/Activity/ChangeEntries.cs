using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Security.Business.Session.Activity;

// Writes the entry of each record that a change touched, so the activity of that record shows it.
internal static class ChangeEntries
{
    // Who made the change and why, when an MCP call or mail sorting made it.
    public sealed record Origin(string Source, string? Agent, string Detail)
    {
        // A change by background work names its own channel. Any other change without an open entry is from the web app.
        public static Origin Of(ICurrentUser user) => new(user.Source ?? "web", null, "");
    }

    // A change to a tag can touch tens of thousands of questions, so the rows are saved in parts.
    public static async Task Add(
        SecurityDbContext db,
        UserKey? key,
        RecordedChange change,
        Origin origin,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        foreach (var part in change.Targets.Chunk(100))
        {
            foreach (var target in part)
            {
                var entry = new ActivityEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = db.UserScope,
                    Source = origin.Source,
                    Agent = origin.Agent,
                    Action = change.Action,
                    Status = "succeeded",
                    Target = target,
                    Detail = origin.Detail,
                    Outcome = Outcome(change),
                    ChangesJson = change.ChangesJson,
                    StartedUtc = now,
                    FinishedUtc = now,
                };
                key.Seal(entry);
                db.Activity.Add(entry);
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    private static string Outcome(RecordedChange change) =>
        change.Action switch
        {
            "task_create" => "Task created.",
            "task_repeat" => "Next task created.",
            "event_create" => "Event created.",
            "question_create" => "Question created.",
            "task_list_create" => "Task list created.",
            "mail_send" => "Email sent.",
            _ => change.Fields == 1 ? "1 field changed." : $"{change.Fields} fields changed.",
        };
}
