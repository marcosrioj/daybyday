using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;

namespace DayByDay.Mail.Business.Message.Sync;

// Finds the record that a new email would repeat. A reminder, a reply or an invitation is a new message about something
// the planner may already hold, so the message ID alone cannot tell. When in doubt the record is created: a repeated
// one can be deleted, but a missing one is never noticed. The comparison runs here and sends nothing to OpenAI.
internal sealed class MailDuplicates(ITasksService tasks, ICalendarService calendar)
{
    private const int Page = 100;

    // For messages of one conversation, and for events that start together.
    private const double Related = 0.5;

    // For a reminder without a date of its own, where only the title and the sender agree.
    private const double Reminder = 0.8;
    private const int ReminderWords = 3;

    public async Task<string?> Task(
        string title,
        DateOnly? date,
        DateOnly today,
        string from,
        string threadId,
        string link,
        CancellationToken ct
    )
    {
        // The model answers the current date when a hiring request gives none, so today is not a stated date.
        var stated = date != today ? date : null;
        var conversation = await Find(new(Status: "open", Search: threadId, Limit: Page), ct);
        var match = conversation.FirstOrDefault(task =>
            Links(task.Description, link)
            && (stated == null || task.DueDate == stated)
            && TitleMatch.Overlap(task.Title, title) >= Related
        );
        if (match != null)
        {
            return match.Id;
        }
        if (stated != null)
        {
            // A reminder that arrives after the work was done repeats it too, so completed tasks count.
            var day = await Find(new(DueFrom: stated, DueTo: stated, Limit: Page), ct);
            return day.FirstOrDefault(task => TitleMatch.Score(task.Title, title) >= TitleMatch.Close)?.Id;
        }
        var words = TitleMatch.Words(title);
        if (words.Count < ReminderWords)
        {
            return null;
        }
        var longest = words.MaxBy(word => word.Length)!;
        var open = await Find(
            new(Status: "open", Search: longest[..Math.Min(longest.Length, Page)], Limit: Page),
            ct
        );
        return open.FirstOrDefault(task =>
            $"\n{task.Description}".Contains($"\nFrom: {from}\n", StringComparison.Ordinal)
            && TitleMatch.Score(task.Title, title) >= Reminder
        )?.Id;
    }

    // The calendar also holds what the provider added by itself, such as an invitation or a booking.
    public async Task<string?> Event(
        CalendarCreateRequestDto draft,
        DateOnly day,
        string link,
        CancellationToken ct
    )
    {
        var page = await calendar.Search(new(day, day.AddDays(1), draft.Zone, Limit: Page), ct);
        return page
            .Events.FirstOrDefault(item =>
                draft.StartUtc is { } start
                    ? item.StartUtc == start
                        && (
                            Links(item.Description, link)
                            || TitleMatch.Overlap(item.Title, draft.Title) >= Related
                        )
                    // An email that gives only the day repeats an event of that day, with or without a time.
                    : (item.StartUtc != null || item.DueDate == day)
                        && TitleMatch.Score(item.Title, draft.Title) >= TitleMatch.Close
            )
            ?.Id;
    }

    private async Task<TaskDto[]> Find(TaskQueryDto filter, CancellationToken ct) =>
        (await tasks.Search(filter, ct)).Tasks.OfType<TaskDto>().ToArray();

    // The link ends with the conversation ID, so a longer ID must not count.
    private static bool Links(string description, string link)
    {
        var at = description.IndexOf(link, StringComparison.Ordinal);
        var end = at + link.Length;
        return at >= 0 && (end == description.Length || !char.IsLetterOrDigit(description[end]));
    }
}
