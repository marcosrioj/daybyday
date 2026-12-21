using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Planning.Business.Overview.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using MediatR;

namespace DayByDay.Planning.Business.Overview.Queries.SearchEverything;

internal sealed class SearchEverythingQueryHandler(
    IGoogleTasksService tasks,
    ICalendarService calendar,
    IQuestionService questions,
    IMailService mail,
    TimeProvider clock
) : IRequestHandler<SearchEverythingQuery, SearchEverythingDto>
{
    // Google lists a calendar range of at most 62 days.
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
            mailHits = [];

        if (use.Contains(OverviewTypes.Tasks))
        {
            var page = await tasks.Search(
                new GoogleTaskQueryDto(Status: "all", Search: term, Fields: "full", Limit: request.Limit),
                ct
            );
            tasksHits = page.Connected
                ? page
                    .Tasks.OfType<GoogleTaskDto>()
                    .Select(task => new SearchHitDto(
                        task.Id,
                        task.Title,
                        (task.DueDate ?? task.Deadline)?.ToString("yyyy-MM-dd"),
                        OverviewText.Snippet(
                            Contains(task.Description, term) ? task.Description : task.Title,
                            term
                        )
                    ))
                    .ToArray()
                : Missing(unavailable, OverviewTypes.Tasks);
        }

        if (use.Contains(OverviewTypes.Events))
        {
            var zone = request.Zone ?? "UTC";
            var from = request.From ?? OverviewZone.Today(zone, clock.GetUtcNow());
            var page = await calendar.Search(
                new CalendarQueryDto(from, from.AddDays(EventWindowDays), zone, term, 0, request.Limit),
                ct
            );
            eventHits = page.Connected
                ? page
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
                    .ToArray()
                : Missing(unavailable, OverviewTypes.Events);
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

        if (use.Contains(OverviewTypes.Mail))
        {
            var text = OverviewText.MailQuery(term);
            try
            {
                var page =
                    text.Length == 0
                        ? new MailSearchPageDto([], null, 0)
                        : await mail.Search(
                            new MailSearchRequestDto(text, null, false, null, request.Limit),
                            ct
                        );
                mailHits = page
                    .Messages.Select(item => new SearchHitDto(
                        item.Id,
                        OverviewText.Clip(item.Subject, 200),
                        item.DateUtc?.ToString("O"),
                        OverviewText.Clip(item.Snippet, 160)
                    ))
                    .ToArray();
            }
            catch (ApiErrorException error) when (OverviewTypes.Unavailable(error))
            {
                unavailable.Add(OverviewTypes.Mail);
            }
        }

        return new(term, tasksHits, eventHits, questionHits, mailHits, skipped, unavailable.ToArray());
    }

    private static bool Contains(string? text, string term) =>
        text != null && OverviewText.Fold(text).Contains(OverviewText.Fold(term), StringComparison.Ordinal);

    private static SearchHitDto[] Missing(List<string> unavailable, string type)
    {
        unavailable.Add(type);
        return [];
    }
}
