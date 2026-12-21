using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Planning.Business.Overview.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using MediatR;

namespace DayByDay.Planning.Business.Overview.Queries.GetChanges;

internal sealed class GetChangesQueryHandler(
    IGoogleTasksService tasks,
    ICalendarService calendar,
    IQuestionService questions,
    IMailService mail,
    IActivityService activity,
    TimeProvider clock
) : IRequestHandler<GetChangesQuery, ChangesDto>
{
    private const int MaxChanges = 500;
    private const int PageSize = 100;
    private const int MaxPages = 5;

    private static readonly string[] Known =
    [
        OverviewTypes.Tasks,
        OverviewTypes.Events,
        OverviewTypes.Questions,
        OverviewTypes.Mail,
        OverviewTypes.Activity,
    ];

    // Actions that only read. They would make every poll report its own earlier polls.
    private static readonly string[] ReadSuffixes = ["_list", "_get", "_search", "_occurrences", "_tags"];
    private static readonly string[] OverviewActions = ["today_context", "search_all", "changes_since"];

    public async Task<ChangesDto> Handle(GetChangesQuery query, CancellationToken ct)
    {
        var request = query.Request;
        var now = clock.GetUtcNow();
        var (use, skipped) = OverviewTypes.Resolve(null, request.Allowed, Known);
        skipped = Known.Except(use).ToArray();
        if (string.IsNullOrEmpty(request.Cursor))
        {
            return new(ChangeCursor.Issue(now), true, [], false, skipped, []);
        }

        var since = ChangeCursor.Read(request.Cursor, now);
        var changes = new List<ChangeDto>();
        var unavailable = new List<string>();

        if (use.Contains(OverviewTypes.Tasks))
        {
            var page = await tasks.Changes(since, ct);
            if (!page.Connected)
            {
                unavailable.Add(OverviewTypes.Tasks);
            }
            // Google Tasks does not say when a task was created. The activity log names the tasks made with
            // task_create, so those read as created. Any other new task reads as updated.
            var made = new HashSet<string>(StringComparer.Ordinal);
            await foreach (var entry in Entries("task_create", "succeeded", since, ct))
            {
                foreach (var part in entry.Target.Split(' '))
                {
                    if (part.StartsWith("task=", StringComparison.Ordinal))
                    {
                        made.Add(part[5..]);
                    }
                }
            }
            changes.AddRange(
                page.Changes.Select(item =>
                {
                    var finished = item.Completed && item.CompletedUtc >= since;
                    var kind =
                        item.Deleted ? "deleted"
                        : finished ? "completed"
                        : made.Contains(item.Id) ? "created"
                        : "updated";
                    return new ChangeDto(
                        OverviewTypes.Tasks,
                        item.Id,
                        kind,
                        item.Title,
                        finished && !item.Deleted ? item.CompletedUtc!.Value : item.UpdatedUtc,
                        new Dictionary<string, string?> { ["listId"] = item.ListId }
                    );
                })
            );
        }

        if (use.Contains(OverviewTypes.Events))
        {
            var page = await calendar.Changes(since, ct);
            if (!page.Connected)
            {
                unavailable.Add(OverviewTypes.Events);
            }
            changes.AddRange(
                page.Changes.Select(item => new ChangeDto(
                    OverviewTypes.Events,
                    item.Id,
                    item.Deleted ? "deleted"
                        : item.CreatedUtc >= since ? "created"
                        : "updated",
                    item.Title,
                    item.UpdatedUtc
                ))
            );
        }

        if (use.Contains(OverviewTypes.Questions))
        {
            for (var index = 0; index < MaxPages; index++)
            {
                var page = await questions.List(
                    null,
                    null,
                    false,
                    index * PageSize,
                    PageSize,
                    ct,
                    updatedFrom: since
                );
                changes.AddRange(
                    page.Items.Select(item => new ChangeDto(
                        OverviewTypes.Questions,
                        item.Id.ToString("D"),
                        item.CreatedUtc >= since ? "created" : "updated",
                        OverviewText.Clip(item.Question, 200),
                        item.UpdatedUtc,
                        new Dictionary<string, string?> { ["version"] = item.Version.ToString() }
                    ))
                );
                if (!page.HasMore)
                {
                    break;
                }
            }
            // A deleted question has no row left. The activity record of its deletion is the only trace.
            await foreach (var entry in Entries("question_delete", "succeeded", since, ct))
            {
                if (
                    entry.Target.StartsWith("question=", StringComparison.Ordinal)
                    && Guid.TryParse(entry.Target[9..], out var id)
                )
                {
                    changes.Add(
                        new(
                            OverviewTypes.Questions,
                            id.ToString("D"),
                            "deleted",
                            "",
                            entry.FinishedUtc ?? entry.StartedUtc
                        )
                    );
                }
            }
        }

        if (use.Contains(OverviewTypes.Mail))
        {
            try
            {
                var page = await mail.Search(
                    new MailSearchRequestDto($"after:{since.ToUnixTimeSeconds()}", null, false, null, 50),
                    ct
                );
                // Metadata only. No body, snippet or attachment leaves Gmail through this tool.
                changes.AddRange(
                    page.Messages.Select(item => new ChangeDto(
                        OverviewTypes.Mail,
                        item.Id,
                        "created",
                        OverviewText.Clip(item.Subject, 200),
                        item.DateUtc ?? since,
                        new Dictionary<string, string?> { ["from"] = OverviewText.Clip(item.From, 200) }
                    ))
                );
            }
            catch (ApiErrorException error) when (OverviewTypes.Unavailable(error))
            {
                unavailable.Add(OverviewTypes.Mail);
            }
        }

        if (use.Contains(OverviewTypes.Activity))
        {
            await foreach (var entry in Entries(null, null, since, ct))
            {
                if (IsRead(entry.Action))
                {
                    continue;
                }
                changes.Add(
                    new(
                        OverviewTypes.Activity,
                        entry.Id.ToString("D"),
                        "created",
                        entry.Action,
                        entry.StartedUtc,
                        new Dictionary<string, string?>
                        {
                            ["status"] = entry.Status,
                            ["source"] = entry.Source,
                            ["target"] = entry.Target,
                        }
                    )
                );
            }
        }

        // Each record appears once, in its latest state. A deletion outranks the rest.
        var latest = changes
            .GroupBy(change => (change.Type, change.Id))
            .Select(group =>
                group.Any(change => change.Kind == "deleted")
                    ? group.Where(change => change.Kind == "deleted").MaxBy(change => change.AtUtc)!
                    : group.MaxBy(change => change.AtUtc)!
            )
            .OrderBy(change => change.AtUtc)
            .ThenBy(change => change.Type, StringComparer.Ordinal)
            .ThenBy(change => change.Id, StringComparer.Ordinal)
            .ToArray();
        var more = latest.Length > MaxChanges;
        var page2 = latest.Take(MaxChanges).ToArray();
        // A full page hands back the time of its last change, so the next call continues from there.
        var next = more ? ChangeCursor.Issue(page2[^1].AtUtc) : ChangeCursor.Issue(now);
        return new(next, false, page2, more, skipped, unavailable.ToArray());
    }

    private static bool IsRead(string action) =>
        OverviewActions.Contains(action)
        || ReadSuffixes.Any(suffix => action.EndsWith(suffix, StringComparison.Ordinal));

    // Newest first, so reading stops at the first entry older than the cursor.
    private async IAsyncEnumerable<Models.Security.Dtos.Activity.ActivityDto> Entries(
        string? action,
        string? status,
        DateTimeOffset since,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct
    )
    {
        for (var index = 0; index < MaxPages; index++)
        {
            var page = await activity.List(index * PageSize, PageSize, status, action, null, null, ct);
            foreach (var entry in page.Items)
            {
                if (entry.StartedUtc < since)
                {
                    yield break;
                }
                yield return entry;
            }
            if (!page.HasMore)
            {
                yield break;
            }
        }
    }
}
