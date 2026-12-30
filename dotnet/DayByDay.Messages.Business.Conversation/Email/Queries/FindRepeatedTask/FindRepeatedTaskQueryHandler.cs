using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.FindRepeatedTask;

internal sealed class FindRepeatedTaskQueryHandler(ITasksService tasks)
    : IRequestHandler<FindRepeatedTaskQuery, string?>
{
    public async Task<string?> Handle(FindRepeatedTaskQuery query, CancellationToken ct)
    {
        // The model answers the current date when a hiring request gives none, so today is not a stated date.
        var stated = query.Date != query.Today ? query.Date : null;
        var conversation = await Find(
            new(Status: "open", Search: query.ThreadId, Limit: RepeatedEmail.Page),
            ct
        );
        var match = conversation.FirstOrDefault(task =>
            RepeatedEmail.Links(task.Description, query.Link)
            && (stated == null || task.DueDate == stated)
            && TitleMatch.Overlap(task.Title, query.Title) >= RepeatedEmail.Related
        );
        if (match != null)
        {
            return match.Id;
        }
        if (stated != null)
        {
            // A reminder that arrives after the work was done repeats it too, so completed tasks count.
            var day = await Find(new(DueFrom: stated, DueTo: stated, Limit: RepeatedEmail.Page), ct);
            return day.FirstOrDefault(task =>
                TitleMatch.Score(task.Title, query.Title) >= TitleMatch.Close
            )?.Id;
        }
        var words = TitleMatch.Words(query.Title);
        if (words.Count < RepeatedEmail.ReminderWords)
        {
            return null;
        }
        var longest = words.MaxBy(word => word.Length)!;
        var open = await Find(
            new(
                Status: "open",
                Search: longest[..Math.Min(longest.Length, RepeatedEmail.Page)],
                Limit: RepeatedEmail.Page
            ),
            ct
        );
        return open.FirstOrDefault(task =>
            $"\n{task.Description}".Contains($"\nFrom: {query.From}\n", StringComparison.Ordinal)
            && TitleMatch.Score(task.Title, query.Title) >= RepeatedEmail.Reminder
        )?.Id;
    }

    private async Task<TaskDto[]> Find(TaskQueryDto filter, CancellationToken ct) =>
        (await tasks.Search(filter, ct)).Tasks.OfType<TaskDto>().ToArray();
}
