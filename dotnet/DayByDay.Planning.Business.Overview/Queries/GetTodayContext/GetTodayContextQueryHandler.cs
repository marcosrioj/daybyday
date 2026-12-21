using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Planning.Business.Overview.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using MediatR;

namespace DayByDay.Planning.Business.Overview.Queries.GetTodayContext;

internal sealed class GetTodayContextQueryHandler(
    IGoogleTasksService tasks,
    ICalendarService calendar,
    IQuestionService questions,
    IMailService mail,
    TimeProvider clock
) : IRequestHandler<GetTodayContextQuery, TodayContextDto>
{
    private const int MaxTasks = 50;
    private const int MaxEvents = 100;
    private const int MaxQuestions = 10;
    private const int MaxSubjects = 5;
    private const int UnreadWindow = 50;
    private const string UnreadQuery = "is:unread newer_than:7d in:inbox";

    public async Task<TodayContextDto> Handle(GetTodayContextQuery query, CancellationToken ct)
    {
        var request = query.Request;
        var now = clock.GetUtcNow();
        var date = request.Date ?? OverviewZone.Today(request.Zone, now);
        OverviewZone.Find(request.Zone);
        var skipped = new List<string>();
        bool Reads(string type)
        {
            var allowed = request.Allowed.Contains(type);
            if (!allowed)
            {
                skipped.Add(type);
            }
            return allowed;
        }

        var connected = true;
        TodayTaskDto[] overdue = [],
            today = [],
            deadlines = [];
        var overdueTotal = 0;
        if (Reads(OverviewTypes.Tasks))
        {
            var page = await tasks.List(ct);
            connected &= page.Connected;
            var open = page.Tasks.Where(task => !task.Completed).ToArray();
            var late = open.Where(task => (task.DueDate ?? task.Deadline) is { } day && day < date)
                .OrderBy(task => task.DueDate ?? task.Deadline)
                .ThenBy(task => task.Title, StringComparer.Ordinal)
                .ToArray();
            overdueTotal = late.Length;
            overdue = late.Take(MaxTasks).Select(Compact).ToArray();
            today = open.Where(task => task.DueDate == date)
                .OrderBy(task => task.Title, StringComparer.Ordinal)
                .Take(MaxTasks)
                .Select(Compact)
                .ToArray();
            deadlines = open.Where(task => task.Deadline == date)
                .OrderBy(task => task.Title, StringComparer.Ordinal)
                .Take(MaxTasks)
                .Select(Compact)
                .ToArray();
        }

        TodayEventDto[] events = [];
        if (Reads(OverviewTypes.Events))
        {
            var page = await calendar.List(date, date.AddDays(1), request.Zone, ct);
            connected &= page.Connected;
            events = page
                .Events.Take(MaxEvents)
                .Select(item => new TodayEventDto(
                    item.Id,
                    item.Title,
                    item.StartUtc == null,
                    item.StartUtc,
                    item.EndUtc,
                    item.DueDate,
                    item.EndDate,
                    item.Location
                ))
                .ToArray();
        }

        TodayQuestionsDto? unanswered = null;
        if (Reads(OverviewTypes.Questions))
        {
            var page = await questions.List(null, null, true, 0, MaxQuestions, ct);
            unanswered = new(
                page.Total,
                page.Items.Select(item => new TodayQuestionDto(
                        item.Id,
                        OverviewText.Clip(item.Question, 200),
                        item.UpdatedUtc
                    ))
                    .ToArray()
            );
        }

        TodayMailDto? unread = null;
        if (Reads(OverviewTypes.Mail))
        {
            try
            {
                var page = await mail.Search(
                    new MailSearchRequestDto(UnreadQuery, null, false, null, UnreadWindow),
                    ct
                );
                unread = new(
                    true,
                    page.Messages.Length,
                    page.NextPageToken != null,
                    page.Messages.Take(MaxSubjects)
                        .Select(item => new TodayMailItemDto(item.Id, OverviewText.Clip(item.Subject, 200)))
                        .ToArray()
                );
            }
            catch (ApiErrorException error) when (OverviewTypes.Unavailable(error))
            {
                unread = new(false, 0, false, []);
            }
        }

        return new(
            now,
            date,
            request.Zone,
            connected,
            overdue,
            overdueTotal,
            today,
            deadlines,
            events,
            unanswered,
            unread,
            skipped.ToArray()
        );
    }

    private static TodayTaskDto Compact(GoogleTaskDto task) =>
        new(task.Id, task.ListId, task.Etag, task.Title, task.DueDate, task.Deadline);
}
