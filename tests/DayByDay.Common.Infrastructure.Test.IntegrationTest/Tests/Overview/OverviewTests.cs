using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.Overview.BusinessRules;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Overview;

public sealed class OverviewTests
{
    private static readonly string[] Everything = ["tasks", "events", "questions", "mail", "activity"];
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);

    private static GoogleTaskDto Task(
        string id,
        string title,
        string? due = null,
        string? deadline = null,
        bool done = false,
        string description = ""
    ) =>
        new(
            id,
            "e-" + id,
            "list",
            title,
            description,
            due == null ? null : DateOnly.Parse(due),
            done,
            false,
            null,
            deadline == null ? null : DateOnly.Parse(deadline),
            null,
            null,
            null,
            []
        );

    private static CalendarEventDto Event(
        string id,
        string title,
        DateTimeOffset? start = null,
        string description = "",
        string location = ""
    ) =>
        new(
            id,
            "e",
            title,
            description,
            null,
            null,
            start,
            start?.AddHours(1),
            false,
            false,
            location,
            null,
            "default",
            "opaque",
            null,
            "default",
            [],
            null,
            null,
            null,
            0
        );

    private static QuestionDto Question(
        string text,
        string? answer = null,
        DateTimeOffset? created = null,
        DateTimeOffset? updated = null
    ) =>
        new(
            Guid.NewGuid(),
            text,
            answer,
            [],
            3,
            created ?? Now.AddDays(-30),
            updated ?? Now.AddHours(-1),
            "web"
        );

    private static MailSummaryDto Mail(string id, string subject, DateTimeOffset? date = null) =>
        new(
            id,
            "t" + id,
            ["INBOX"],
            "Sam <sam@example.test>",
            "me@example.test",
            subject,
            date ?? Now.AddHours(-2),
            "Private snippet",
            true,
            false
        );

    private static Overview Today(out List<MailSearchRequestDto> mailRequests)
    {
        var overview = new Overview(Now);
        overview.Tasks.Answers["List"] = _ =>
            System.Threading.Tasks.Task.FromResult(
                new GoogleTaskPageDto(
                    true,
                    [new("list", "Inbox")],
                    [
                        Task("a", "Overdue by date", due: "2026-12-18"),
                        Task("b", "Overdue by deadline only", deadline: "2026-12-20"),
                        Task("c", "Done long ago", due: "2026-12-01", done: true),
                        Task("d", "Today's task", due: "2026-12-21"),
                        Task("e", "Deadline today", due: "2026-12-30", deadline: "2026-12-21"),
                        Task("f", "Later", due: "2026-12-25"),
                        Task("g", "No dates"),
                    ]
                )
            );
        overview.Calendar.Answers["List"] = args =>
        {
            Assert.Equal(new DateOnly(2026, 12, 21), args[0]);
            Assert.Equal(new DateOnly(2026, 12, 22), args[1]);
            Assert.Equal("UTC", args[2]);
            return System.Threading.Tasks.Task.FromResult(
                new CalendarPageDto(true, [Event("ev", "Stand-up", Now.AddHours(1), location: "Room 2")])
            );
        };
        overview.Questions.Answers["List"] = args =>
        {
            Assert.Equal(true, args[2]);
            return System.Threading.Tasks.Task.FromResult(
                new QuestionPageDto([Question("Which vendor?")], false, 4)
            );
        };
        var requests = new List<MailSearchRequestDto>();
        mailRequests = requests;
        overview.Mail.Answers["Search"] = args =>
        {
            requests.Add((MailSearchRequestDto)args[0]!);
            return System.Threading.Tasks.Task.FromResult(
                new MailSearchPageDto(
                    Enumerable.Range(1, 7).Select(i => Mail("m" + i, "Subject " + i)).ToArray(),
                    "more",
                    90
                )
            );
        };
        return overview;
    }

    [Fact]
    public async Task TodayGroupsOpenTasksByDateAndAddsEventsQuestionsAndMail()
    {
        var overview = Today(out var mailRequests);
        var today = await overview.Service.Today(new("UTC", null, Everything), default);

        Assert.Equal(new DateOnly(2026, 12, 21), today.Date);
        Assert.Equal(Now, today.GeneratedUtc);
        Assert.Equal("UTC", today.Zone);
        Assert.True(today.Connected);
        Assert.Equal(["a", "b"], today.OverdueTasks.Select(task => task.Id));
        Assert.Equal(2, today.OverdueTotal);
        Assert.Equal(["d"], today.TodayTasks.Select(task => task.Id));
        Assert.Equal(["e"], today.DeadlineTasks.Select(task => task.Id));
        Assert.Equal("e-d", today.TodayTasks[0].Etag);
        var item = Assert.Single(today.Events);
        Assert.Equal(("Stand-up", "Room 2", false), (item.Title, item.Location, item.AllDay));
        Assert.Equal(4, today.Questions!.Total);
        Assert.Equal("Which vendor?", Assert.Single(today.Questions.Items).Question);
        Assert.Equal(7, today.Mail!.UnreadRecent);
        Assert.True(today.Mail.HasMore);
        Assert.Equal(
            ["Subject 1", "Subject 2", "Subject 3", "Subject 4", "Subject 5"],
            today.Mail.Subjects.Select(mail => mail.Subject)
        );
        Assert.Empty(today.Skipped);
        var request = Assert.Single(mailRequests);
        Assert.Contains("is:unread", request.Query);
        Assert.Contains("newer_than:7d", request.Query);
    }

    [Fact]
    public async Task TodayUsesTheDateInTheCallersZone()
    {
        var overview = Today(out _);
        overview.Clock.Now = new(2026, 12, 21, 2, 0, 0, TimeSpan.Zero);
        overview.Calendar.Answers["List"] = args =>
        {
            Assert.Equal(new DateOnly(2026, 12, 20), args[0]);
            return System.Threading.Tasks.Task.FromResult(new CalendarPageDto(true, []));
        };
        var today = await overview.Service.Today(new("America/Toronto", null, Everything), default);
        Assert.Equal(new DateOnly(2026, 12, 20), today.Date);
        // A named date wins over the clock.
        overview.Calendar.Answers["List"] = _ =>
            System.Threading.Tasks.Task.FromResult(new CalendarPageDto(true, []));
        var named = await overview.Service.Today(new("UTC", new DateOnly(2026, 12, 18), Everything), default);
        Assert.Equal(new DateOnly(2026, 12, 18), named.Date);
        Assert.Equal(["a"], named.TodayTasks.Select(task => task.Id));
    }

    [Fact]
    public async Task TodayLeavesOutWhatTheKeyMayNotReadAndNeverCallsIt()
    {
        var overview = Today(out _);
        var today = await overview.Service.Today(new("UTC", null, ["tasks"]), default);
        Assert.Empty(today.Events);
        Assert.Null(today.Questions);
        Assert.Null(today.Mail);
        Assert.Equal(["events", "questions", "mail"], today.Skipped);
        Assert.Equal(["List"], overview.Tasks.Calls);
        Assert.Empty(overview.Calendar.Calls);
        Assert.Empty(overview.Questions.Calls);
        Assert.Empty(overview.Mail.Calls);
    }

    [Fact]
    public async Task TodayReportsDisconnectedProvidersInsteadOfFailing()
    {
        var overview = Today(out _);
        overview.Mail.Answers["Search"] = _ => throw new ApiErrorException("gmail_disconnected");
        overview.Tasks.Answers["List"] = _ =>
            System.Threading.Tasks.Task.FromResult(new GoogleTaskPageDto(false, [], []));
        var today = await overview.Service.Today(new("UTC", null, Everything), default);
        Assert.False(today.Connected);
        Assert.Empty(today.OverdueTasks);
        Assert.False(today.Mail!.Connected);
        Assert.Equal(0, today.Mail.UnreadRecent);
    }

    [Fact]
    public async Task TodayRejectsUnknownZonesAndPassesOtherMailFailuresOn()
    {
        var overview = Today(out _);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            overview.Service.Today(new("Nowhere/Land", null, Everything), default)
        );
        Assert.Equal("invalid_zone", error.Message);
        overview.Mail.Answers["Search"] = _ => throw new ApiErrorException("invalid_page");
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            overview.Service.Today(new("UTC", null, Everything), default)
        );
    }

    [Fact]
    public async Task SearchGroupsHitsByTypeIgnoringAccentsAndCase()
    {
        var overview = new Overview(Now);
        GoogleTaskQueryDto? filter = null;
        CalendarQueryDto? window = null;
        overview.Tasks.Answers["Search"] = args =>
        {
            filter = (GoogleTaskQueryDto)args[0]!;
            return System.Threading.Tasks.Task.FromResult(
                new GoogleTaskQueryPageDto(
                    true,
                    [],
                    [
                        Task(
                            "t1",
                            "Prepare",
                            due: "2026-12-22",
                            description: "Agenda for the REUNIÃO with the vendor"
                        ),
                    ],
                    false
                )
            );
        };
        overview.Calendar.Answers["Search"] = args =>
        {
            window = (CalendarQueryDto)args[0]!;
            return System.Threading.Tasks.Task.FromResult(
                new CalendarQueryPageDto(true, [Event("ev1", "Reunião trimestral", Now.AddDays(2))], false)
            );
        };
        overview.Questions.Answers["List"] = args =>
        {
            Assert.Equal("reuniao", args[0]);
            Assert.Equal(true, args[10]);
            return System.Threading.Tasks.Task.FromResult(
                new QuestionPageDto([Question("How long is a reunião?", answer: "Thirty minutes.")], false, 1)
            );
        };
        overview.Mail.Answers["Search"] = args =>
        {
            Assert.Equal("reuniao", ((MailSearchRequestDto)args[0]!).Query);
            return System.Threading.Tasks.Task.FromResult(
                new MailSearchPageDto([Mail("m1", "Re: reunião")], null, 1)
            );
        };

        var found = await overview.Service.Search(new("reuniao", null, Everything, 5, "UTC", null), default);

        Assert.Equal("reuniao", found.Query);
        var task = Assert.Single(found.Tasks);
        Assert.Equal(("t1", "Prepare", "2026-12-22"), (task.Id, task.Title, task.Date));
        Assert.Contains("REUNIÃO", task.Snippet);
        Assert.Equal("Reunião trimestral", Assert.Single(found.Events).Title);
        Assert.Equal("How long is a reunião?", Assert.Single(found.Questions).Title);
        var mail = Assert.Single(found.Mail);
        Assert.Equal(("m1", "Re: reunião"), (mail.Id, mail.Title));
        Assert.Empty(found.Skipped);
        Assert.Empty(found.Unavailable);
        Assert.Equal(("all", "full", 5), (filter!.Status, filter.Fields, filter.Limit));
        Assert.Equal(new DateOnly(2026, 12, 21), window!.From);
        Assert.Equal(new DateOnly(2027, 2, 21), window.To);
    }

    [Fact]
    public async Task SearchHonoursTypesPermissionsAndProviderFailures()
    {
        var overview = new Overview(Now);
        overview.Questions.Answers["List"] = _ =>
            System.Threading.Tasks.Task.FromResult(new QuestionPageDto([], false, 0));
        overview.Mail.Answers["Search"] = _ => throw new ApiErrorException("gmail_denied");
        overview.Tasks.Answers["Search"] = _ =>
            System.Threading.Tasks.Task.FromResult(new GoogleTaskQueryPageDto(false, [], [], false));

        var found = await overview.Service.Search(
            new(
                "x",
                ["questions", "mail", "tasks", "events"],
                ["questions", "mail", "tasks"],
                10,
                null,
                null
            ),
            default
        );
        Assert.Equal(["events"], found.Skipped);
        Assert.Equal(["tasks", "mail"], found.Unavailable);
        Assert.Empty(overview.Calendar.Calls);

        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            overview.Service.Search(new("x", ["notes"], Everything, 10, null, null), default)
        );
        Assert.Equal("invalid_filter", error.Message);
        Assert.Equal("types", error.Details!["field"]);
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("   ", 10)]
    [InlineData("x", 0)]
    [InlineData("x", 26)]
    public async Task SearchRejectsAnEmptyQueryAndLimitsOutsideTheRange(string query, int limit)
    {
        var overview = new Overview(Now);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            overview.Service.Search(new(query, null, Everything, limit, null, null), default)
        );
        Assert.Equal("invalid_filter", error.Message);
        Assert.Empty(overview.Tasks.Calls);
    }

    [Fact]
    public async Task SearchSendsGmailOnlyPlainWords()
    {
        var overview = new Overview(Now);
        string? sent = null;
        overview.Mail.Answers["Search"] = args =>
        {
            sent = ((MailSearchRequestDto)args[0]!).Query;
            return System.Threading.Tasks.Task.FromResult(new MailSearchPageDto([], null, 0));
        };
        await overview.Service.Search(
            new("from:boss \"quarterly plan\" -spam OR (x)", ["mail"], Everything, 10, null, null),
            default
        );
        Assert.Equal("from boss quarterly plan spam x", sent);
        // Nothing left to search means no call to Gmail.
        overview.Mail.Calls.Clear();
        var none = await overview.Service.Search(new("-:()", ["mail"], Everything, 10, null, null), default);
        Assert.Empty(none.Mail);
        Assert.Empty(overview.Mail.Calls);
    }

    [Fact]
    public void SnippetsCentreOnTheMatchWithoutSplittingTextOrAccents()
    {
        var text =
            string.Concat(Enumerable.Repeat("filler ", 30))
            + "the Reunião is at noon "
            + string.Concat(Enumerable.Repeat("tail ", 40));
        var snippet = OverviewText.Snippet(text, "REUNIAO");
        Assert.Contains("Reunião", snippet);
        Assert.StartsWith("…", snippet);
        Assert.EndsWith("…", snippet);
        Assert.True(snippet.Length < 200);
        Assert.Equal("Plain text only", OverviewText.Snippet("Plain\n text   only", "absent"));
        Assert.Equal("", OverviewText.Snippet(null, "x"));
        // A cut never leaves half of a surrogate pair.
        Assert.Equal("😀😀😀😀…", OverviewText.Clip("😀😀😀😀😀", 9));
    }

    private static Overview Changes(Action<Overview>? configure = null)
    {
        var overview = new Overview(Now);
        overview.Tasks.Answers["Changes"] = _ =>
            System.Threading.Tasks.Task.FromResult(new GoogleTaskChangePageDto(true, []));
        overview.Calendar.Answers["Changes"] = _ =>
            System.Threading.Tasks.Task.FromResult(new CalendarChangePageDto(true, []));
        overview.Questions.Answers["List"] = _ =>
            System.Threading.Tasks.Task.FromResult(new QuestionPageDto([], false, 0));
        overview.Mail.Answers["Search"] = _ =>
            System.Threading.Tasks.Task.FromResult(new MailSearchPageDto([], null, 0));
        overview.Activity.Answers["List"] = _ =>
            System.Threading.Tasks.Task.FromResult(new ActivityPageDto([], false, 0));
        configure?.Invoke(overview);
        return overview;
    }

    private static string Cursor(DateTimeOffset at) => ChangeCursor.Issue(at);

    [Fact]
    public async Task WithoutACursorTheReplyIsOnlyTheStartingPoint()
    {
        var overview = Changes();
        var first = await overview.Service.Changes(new(null, Everything), default);
        Assert.True(first.Initial);
        Assert.Empty(first.Changes);
        Assert.False(first.HasMore);
        Assert.Equal(Now, ChangeCursor.Read(first.Cursor, Now));
        Assert.Empty(overview.Tasks.Calls);
        Assert.Empty(overview.Mail.Calls);
        // An empty string means no cursor.
        Assert.True((await overview.Service.Changes(new("", Everything), default)).Initial);
    }

    [Fact]
    public async Task ChangesReportEachRecordOnceInItsLatestState()
    {
        var since = Now.AddHours(-3);
        var deletedQuestion = Guid.NewGuid();
        var overview = Changes(o =>
        {
            o.Tasks.Answers["Changes"] = _ =>
                System.Threading.Tasks.Task.FromResult(
                    new GoogleTaskChangePageDto(
                        true,
                        [
                            new("t-deleted", "list", "Gone", false, true, Now.AddHours(-2), null),
                            new(
                                "t-done",
                                "list",
                                "Finished",
                                true,
                                false,
                                Now.AddMinutes(-90),
                                Now.AddMinutes(-91)
                            ),
                            new(
                                "t-old-done",
                                "list",
                                "Done earlier, renamed",
                                true,
                                false,
                                Now.AddMinutes(-80),
                                Now.AddDays(-9)
                            ),
                            new("t-edited", "list", "Edited", false, false, Now.AddMinutes(-70), null),
                            new(
                                "t-made",
                                "list",
                                "Made by task_create",
                                false,
                                false,
                                Now.AddMinutes(-60),
                                null
                            ),
                            new(
                                "t-made-done",
                                "list",
                                "Made, then finished",
                                true,
                                false,
                                Now.AddMinutes(-55),
                                Now.AddMinutes(-55)
                            ),
                        ]
                    )
                );
            o.Calendar.Answers["Changes"] = _ =>
                System.Threading.Tasks.Task.FromResult(
                    new CalendarChangePageDto(
                        true,
                        [
                            new("e-new", "Lunch", false, Now.AddHours(-1), Now.AddHours(-1)),
                            new("e-edit", "Review", false, Now.AddDays(-5), Now.AddMinutes(-50)),
                            new("e-cancelled", "Cancelled", true, Now.AddDays(-5), Now.AddMinutes(-40)),
                        ]
                    )
                );
            var created = Question("Brand new?", created: Now.AddMinutes(-30), updated: Now.AddMinutes(-30));
            var edited = Question("Edited?", created: Now.AddDays(-9), updated: Now.AddMinutes(-20));
            o.Questions.Answers["List"] = args =>
            {
                Assert.Equal(since, args[7]);
                return System.Threading.Tasks.Task.FromResult(
                    new QuestionPageDto([created, edited], false, 2)
                );
            };
            o.Mail.Answers["Search"] = args =>
            {
                Assert.Equal($"after:{since.ToUnixTimeSeconds()}", ((MailSearchRequestDto)args[0]!).Query);
                return System.Threading.Tasks.Task.FromResult(
                    new MailSearchPageDto([Mail("m1", "Invoice", Now.AddMinutes(-10))], null, 1)
                );
            };
            ActivityDto Entry(string action, string target, int minutesAgo, string status = "succeeded") =>
                new(
                    Guid.NewGuid(),
                    null,
                    "mcp",
                    action,
                    status,
                    target,
                    "Private detail",
                    "Private outcome",
                    Now.AddMinutes(-minutesAgo),
                    Now.AddMinutes(-minutesAgo)
                );
            o.Activity.Answers["List"] = args =>
            {
                var action = (string?)args[3];
                ActivityDto[] all =
                [
                    Entry("task_update", "list=x task=y", 5),
                    Entry("task_create", "list=l task=t-made", 15),
                    Entry("task_create", "list=l task=t-made-done", 16),
                    Entry("tasks_list", "Google task lists", 6),
                    Entry("changes_since", "overview changes", 7),
                    Entry("question_delete", $"question={deletedQuestion:D}", 8),
                    Entry("question_delete", "question=not-a-guid", 9),
                    Entry("mail_search", "gmail", 10),
                    Entry("task_create", "list=x", 600),
                ];
                var items = all.Where(entry => action == null || entry.Action == action).ToArray();
                return System.Threading.Tasks.Task.FromResult(
                    new ActivityPageDto(items, false, items.Length)
                );
            };
        });

        var result = await overview.Service.Changes(new(Cursor(since), Everything), default);

        Assert.False(result.Initial);
        Assert.False(result.HasMore);
        string Kind(string type, string id) =>
            Assert.Single(result.Changes, change => change.Type == type && change.Id == id).Kind;
        Assert.Equal("deleted", Kind("tasks", "t-deleted"));
        Assert.Equal("completed", Kind("tasks", "t-done"));
        Assert.Equal("updated", Kind("tasks", "t-old-done"));
        Assert.Equal("updated", Kind("tasks", "t-edited"));
        // A step taken through DayByDay is a change of its own, next to the state Google holds.
        string[] Kinds(string id) =>
            result
                .Changes.Where(change => change.Type == "tasks" && change.Id == id)
                .Select(change => change.Kind)
                .Order()
                .ToArray();
        Assert.Equal(["created", "updated"], Kinds("t-made"));
        Assert.Equal(["completed", "created"], Kinds("t-made-done"));
        Assert.Equal("created", Kind("events", "e-new"));
        Assert.Equal("updated", Kind("events", "e-edit"));
        Assert.Equal("deleted", Kind("events", "e-cancelled"));
        Assert.Equal(
            2,
            result.Changes.Count(change => change.Type == "questions" && change.Kind != "deleted")
        );
        Assert.Contains(result.Changes, change =>
            change is { Type: "questions", Kind: "created", Title: "Brand new?" }
        );
        Assert.Contains(result.Changes, change =>
            change is { Type: "questions", Kind: "updated", Title: "Edited?" }
        );
        Assert.Equal("deleted", Kind("questions", deletedQuestion.ToString("D")));
        var mail = Assert.Single(result.Changes, change => change.Type == "mail");
        Assert.Equal(("m1", "Invoice", "Sam <sam@example.test>"), (mail.Id, mail.Title, mail.Meta!["from"]));
        // Mail carries metadata only.
        Assert.DoesNotContain("Private snippet", System.Text.Json.JsonSerializer.Serialize(result));
        // Reads, the overview tools and entries older than the cursor are not changes.
        Assert.Equal(
            ["question_delete", "question_delete", "task_create", "task_create", "task_update"],
            result
                .Changes.Where(change => change.Type == "activity")
                .Select(change => change.Title)
                .OrderBy(title => title)
        );
        Assert.DoesNotContain("Private detail", System.Text.Json.JsonSerializer.Serialize(result));
        Assert.Equal(
            result.Changes.OrderBy(change => change.AtUtc).Select(change => change.Id),
            result.Changes.Select(change => change.Id)
        );
        Assert.Equal(Now, ChangeCursor.Read(result.Cursor, Now));
    }

    [Fact]
    public async Task ATaskCreatedEditedCompletedAndDeletedThroughDayByDayShowsEachStep()
    {
        var since = Now.AddHours(-1);
        ActivityDto Step(string action, int minutesAgo) =>
            new(
                Guid.NewGuid(),
                null,
                "mcp",
                action,
                "succeeded",
                "list=l task=t9",
                "",
                "",
                Now.AddMinutes(-minutesAgo),
                Now.AddMinutes(-minutesAgo)
            );
        var overview = Changes(o =>
        {
            // Google keeps only the last state: deleted, and still marked completed.
            o.Tasks.Answers["Changes"] = _ =>
                System.Threading.Tasks.Task.FromResult(
                    new GoogleTaskChangePageDto(
                        true,
                        [new("t9", "l", "Final title", true, true, Now.AddMinutes(-10), Now.AddMinutes(-20))]
                    )
                );
            o.Activity.Answers["List"] = args =>
            {
                var items = new[]
                {
                    Step("task_delete", 10),
                    Step("task_completion", 20),
                    Step("task_update", 30),
                    Step("task_create", 40),
                };
                return System.Threading.Tasks.Task.FromResult(
                    new ActivityPageDto(items, false, items.Length)
                );
            };
        });
        var result = await overview.Service.Changes(new(Cursor(since), ["tasks"]), default);
        Assert.Equal(
            [
                ("created", "Final title"),
                ("updated", "Final title"),
                ("completed", "Final title"),
                ("deleted", "Final title"),
            ],
            result.Changes.Select(change => (change.Kind, change.Title))
        );
        Assert.All(result.Changes, change => Assert.Equal("t9", change.Id));
        Assert.Equal(
            ["created", "updated", "completed", "deleted"],
            result.Changes.OrderBy(change => change.AtUtc).Select(change => change.Kind)
        );
    }

    [Fact]
    public async Task ADeletionOutranksEarlierStatesOfTheSameRecord()
    {
        var id = Guid.NewGuid();
        var overview = Changes(o =>
        {
            o.Questions.Answers["List"] = _ =>
                System.Threading.Tasks.Task.FromResult(
                    new QuestionPageDto(
                        [
                            Question(
                                "Soon gone",
                                created: Now.AddMinutes(-30),
                                updated: Now.AddMinutes(-20)
                            ) with
                            {
                                Id = id,
                            },
                        ],
                        false,
                        1
                    )
                );
            o.Activity.Answers["List"] = args =>
                System.Threading.Tasks.Task.FromResult(
                    new ActivityPageDto(
                        (string?)args[3] == "question_delete"
                            ?
                            [
                                new(
                                    Guid.NewGuid(),
                                    null,
                                    "web",
                                    "question_delete",
                                    "succeeded",
                                    $"question={id:D}",
                                    "",
                                    "",
                                    Now.AddMinutes(-10),
                                    Now.AddMinutes(-10)
                                ),
                            ]
                            : [],
                        false,
                        1
                    )
                );
        });
        var result = await overview.Service.Changes(new(Cursor(Now.AddHours(-1)), ["questions"]), default);
        var change = Assert.Single(result.Changes);
        Assert.Equal(("deleted", id.ToString("D")), (change.Kind, change.Id));
    }

    [Fact]
    public async Task OnlyTheAreasTheKeyMayReadAreQueried()
    {
        var overview = Changes();
        var result = await overview.Service.Changes(new(Cursor(Now.AddHours(-1)), ["questions"]), default);
        Assert.Equal(["tasks", "events", "mail", "activity"], result.Skipped);
        Assert.Empty(overview.Tasks.Calls);
        Assert.Empty(overview.Calendar.Calls);
        Assert.Empty(overview.Mail.Calls);
        Assert.Equal(["List"], overview.Questions.Calls.Distinct());
    }

    [Fact]
    public async Task ADisconnectedProviderIsNamedAndTheRestStillAnswers()
    {
        var overview = Changes(o =>
        {
            o.Tasks.Answers["Changes"] = _ =>
                System.Threading.Tasks.Task.FromResult(new GoogleTaskChangePageDto(false, []));
            o.Mail.Answers["Search"] = _ => throw new ApiErrorException("gmail_disconnected");
        });
        var result = await overview.Service.Changes(new(Cursor(Now.AddHours(-1)), Everything), default);
        Assert.Equal(["tasks", "mail"], result.Unavailable);
    }

    [Fact]
    public async Task ACursorLivesSevenDaysAndOnlyThoseIssuedHere()
    {
        var overview = Changes();
        // Six days is still valid. Eight is expired.
        await overview.Service.Changes(new(Cursor(Now.AddDays(-6)), Everything), default);
        var expired = await Assert.ThrowsAsync<ApiErrorException>(() =>
            overview.Service.Changes(new(Cursor(Now.AddDays(-8)), Everything), default)
        );
        Assert.Equal("cursor_expired", expired.Message);
        foreach (
            var bad in new[]
            {
                "garbage",
                "c1.",
                "c1.!!!",
                "c1.AAAA",
                "c2.MjAyNjEyMjAxMDAwMDAwMDA",
                new string('a', 80),
                Cursor(Now.AddHours(2)),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                overview.Service.Changes(new(bad, Everything), default)
            );
            Assert.Equal("invalid_cursor", error.Message);
            Assert.Equal("CURSOR_EXPIRED", ApiErrorCatalog.Describe(error).Code);
        }
    }

    [Fact]
    public async Task AFullPageReturnsACursorThatContinuesWhereItStopped()
    {
        var overview = Changes(o =>
            o.Tasks.Answers["Changes"] = _ =>
                System.Threading.Tasks.Task.FromResult(
                    new GoogleTaskChangePageDto(
                        true,
                        Enumerable
                            .Range(0, 600)
                            .Select(i => new GoogleTaskChangeDto(
                                "t" + i,
                                "list",
                                "T" + i,
                                false,
                                false,
                                Now.AddHours(-3).AddSeconds(i),
                                null
                            ))
                            .ToArray()
                    )
                )
        );
        var result = await overview.Service.Changes(new(Cursor(Now.AddHours(-4)), ["tasks"]), default);
        Assert.True(result.HasMore);
        Assert.Equal(500, result.Changes.Length);
        Assert.Equal("t0", result.Changes[0].Id);
        Assert.Equal(result.Changes[^1].AtUtc, ChangeCursor.Read(result.Cursor, Now));
    }

    [Fact]
    public void ACursorRoundTripsAndKeepsMillisecondPrecision()
    {
        var at = new DateTimeOffset(2026, 12, 20, 10, 11, 12, 345, TimeSpan.Zero);
        Assert.Equal(at, ChangeCursor.Read(ChangeCursor.Issue(at), Now));
    }

    [Fact]
    public void ZonesAreValidated()
    {
        Assert.Equal(
            new DateOnly(2026, 12, 21),
            OverviewZone.Today("Asia/Tokyo", new DateTimeOffset(2026, 12, 21, 1, 0, 0, TimeSpan.Zero))
        );
        foreach (var bad in new string?[] { null, "", " ", "Mars/Base", new string('z', 70) })
        {
            Assert.Equal(
                "invalid_zone",
                Assert.Throws<ApiErrorException>(() => OverviewZone.Find(bad)).Message
            );
        }
    }
}
