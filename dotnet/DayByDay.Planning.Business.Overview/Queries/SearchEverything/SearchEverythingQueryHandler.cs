using DayByDay.Memory.Business.Question.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.Overview.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using MediatR;

namespace DayByDay.Planning.Business.Overview.Queries.SearchEverything;

internal sealed class SearchEverythingQueryHandler(
    ITasksService tasks,
    ICalendarService calendar,
    IQuestionService questions,
    IMailboxService mailboxes,
    TimeProvider clock
) : IRequestHandler<SearchEverythingQuery, SearchEverythingDto>
{
    // The calendar lists a range of at most 62 days.
    private const int EventWindowDays = 62;

    public async Task<SearchEverythingDto> Handle(SearchEverythingQuery query, CancellationToken ct)
    {
        var request = query.Request;
        var term = request.Query?.Trim() ?? "";
        if (term.Length is 0 or > OverviewText.MaxQuery)
        {
            throw OverviewTypes.Invalid("query", $"Use 1–{OverviewText.MaxQuery} characters.");
        }
        if (request.Limit is < 1 or > 25)
        {
            throw OverviewTypes.Invalid("limit", "Use 1–25.");
        }
        var (use, skipped) = OverviewTypes.Resolve(request.Types, request.Allowed, OverviewTypes.Searchable);
        var unavailable = new List<string>();
        SearchHitDto[] tasksHits = [],
            eventHits = [],
            questionHits = [],
            emailHits = [];

        if (use.Contains(OverviewTypes.Tasks))
        {
            // Open tasks come first. Completed ones only take the places that are left, so they never hide work to do.
            var found = await Tasks("open", request.Limit);
            if (found.Length < request.Limit)
            {
                found = [.. found, .. await Tasks("completed", request.Limit - found.Length)];
            }
            tasksHits = found
                .Select(task => new SearchHitDto(
                    task.Id,
                    task.Title,
                    (task.DueDate ?? task.Deadline)?.ToString("yyyy-MM-dd"),
                    OverviewText.Snippet(
                        Contains(task.Description, term) ? task.Description : task.Title,
                        term
                    )
                ))
                .ToArray();
        }

        if (use.Contains(OverviewTypes.Events))
        {
            var zone = request.Zone ?? "UTC";
            var from = request.From ?? OverviewZone.Today(zone, clock.GetUtcNow());
            var page = await calendar.Search(
                new CalendarQueryDto(from, from.AddDays(EventWindowDays), zone, term, 0, request.Limit),
                ct
            );
            eventHits = page
                .Events.Select(item => new SearchHitDto(
                    item.Id,
                    item.Title,
                    item.StartUtc?.ToString("O") ?? item.DueDate?.ToString("yyyy-MM-dd"),
                    OverviewText.Snippet(
                        Contains(item.Description, term) ? item.Description
                            : Contains(item.Location, term) ? item.Location
                            : item.Title,
                        term
                    )
                ))
                .ToArray();
        }

        if (use.Contains(OverviewTypes.Questions))
        {
            var page = await questions.List(term, null, false, 0, request.Limit, ct, ignoreAccents: true);
            questionHits = page
                .Items.Select(item => new SearchHitDto(
                    item.Id.ToString("D"),
                    OverviewText.Clip(item.Question, 200),
                    item.UpdatedUtc.ToString("O"),
                    OverviewText.Snippet(Contains(item.Answer, term) ? item.Answer : item.Question, term)
                ))
                .ToArray();
        }

        if (use.Contains(OverviewTypes.Email))
        {
            var pages = await mailboxes.Find(new(term, Limit: request.Limit), ct);
            emailHits = pages
                .SelectMany(page => page.Messages.Select(item => (page.AccountId, Item: item)))
                .OrderByDescending(one => one.Item.DateUtc)
                .Take(request.Limit)
                .Select(one => new SearchHitDto(
                    one.Item.RemoteId,
                    OverviewText.Clip(one.Item.Subject, 200),
                    one.Item.DateUtc?.ToString("O"),
                    OverviewText.Clip(one.Item.Snippet, 160),
                    one.AccountId
                ))
                .ToArray();
            if (pages.Length == 0 || pages.Any(page => page.Problem != null))
            {
                unavailable.Add(OverviewTypes.Email);
            }
        }

        return new(term, tasksHits, eventHits, questionHits, emailHits, skipped, unavailable.ToArray());

        async Task<TaskDto[]> Tasks(string status, int limit)
        {
            var page = await tasks.Search(
                new TaskQueryDto(Status: status, Search: term, Fields: "full", Limit: limit),
                ct
            );
            return [.. page.Tasks.OfType<TaskDto>()];
        }
    }

    private static bool Contains(string? text, string term) =>
        text != null && OverviewText.Fold(text).Contains(OverviewText.Fold(term), StringComparison.Ordinal);
}
