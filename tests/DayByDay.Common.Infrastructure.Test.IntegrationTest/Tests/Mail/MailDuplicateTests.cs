using System.Text.Json;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// Several emails about one thing make one record. The planner, its database and the sync engine are the real ones.
[Collection("planning")]
public sealed class MailDuplicateTests(PlanningDatabase database)
{
    private const string Billing = "Billing <billing@example.test>";

    private sealed class Sorter : IDisposable
    {
        private readonly GmailFake gmail = new();
        private readonly OpenAiFake openai = new();
        private readonly MemoryDocuments documents = new();
        private int count;

        // The inbox message the next Sort reads again, as a second delivery of it would.
        public string? Again { get; set; }

        public Sorter(PlanningDatabase database, FakeGoogle? google = null)
        {
            Harness = new(
                database.Source!,
                now: new DateTimeOffset(2026, 12, 18, 20, 0, 0, TimeSpan.Zero),
                configure: services => services.AddOnly(google ?? new FakeGoogle())
            );
            Harness.Get<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
            {
                Items = { [WriteSource.ItemKey] = WriteSource.Mail },
            };
        }

        public PlanningHarness Harness { get; }
        public ActivityFake Activity { get; } = new();

        public void Dispose() => Harness.Dispose();

        public Task<TriageResult> Sort(
            string kind,
            string title,
            string? date,
            string? start = null,
            string thread = "",
            string from = Billing
        )
        {
            var id = Again ?? "m" + ++count;
            gmail.Messages[id] = GmailFake.InThread(
                thread.Length == 0 ? "thread" + id : thread,
                id,
                from,
                "Subject",
                "Synthetic body."
            );
            openai.Outputs.Enqueue(
                JsonSerializer.Serialize(
                    new Dictionary<string, string?>
                    {
                        ["decision"] = kind,
                        ["reason"] = "Synthetic reason.",
                        ["title"] = title,
                        ["notes"] = "Synthetic notes.",
                        ["preparation"] = null,
                        ["date"] = date,
                        ["start_time"] = start,
                        ["end_time"] = null,
                        ["location"] = null,
                    }
                )
            );
            var access = new MailSession(
                new GoogleMail(gmail.CreateClient(""), new PushSettings().At(null)),
                "user@example.test",
                "fixture-token"
            );
            var settings = new MailState
            {
                TriageEnabled = true,
                TaskListId = "@default",
                Zone = "UTC",
            };
            var store = new MailStore(documents, Harness.User.UserId);
            return new MailTriage(
                openai,
                Harness.Tasks,
                Harness.Calendar,
                Harness.Get<OperationContext>(),
                Activity,
                store,
                Harness.Clock
            ).Handle(access, id, settings, default);
        }

        public async Task<string[]> Titles(bool events = false)
        {
            await using var db = Harness.Db();
            var user = Harness.User.UserId;
            return events
                ? await db
                    .Events.Where(row => row.UserId == user && row.DeletedUtc == null)
                    .OrderBy(row => row.Title)
                    .Select(row => row.Title)
                    .ToArrayAsync()
                : await db
                    .Tasks.Where(row => row.UserId == user && row.DeletedUtc == null)
                    .OrderBy(row => row.Title)
                    .Select(row => row.Title)
                    .ToArrayAsync();
        }
    }

    [PlanningFact]
    public async Task ARepliedConversationKeepsOneOpenTask()
    {
        using var sorter = new Sorter(database);
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort("task", "Send Ana the lease", null, thread: "t1")
        );
        Assert.Equal(
            TriageResult.Ignored,
            await sorter.Sort("task", "Reply to Ana about the lease", null, thread: "t1")
        );
        // A hiring reminder on a later day carries that day as its date.
        Assert.Equal(
            TriageResult.Ignored,
            await sorter.Sort("task", "Send Ana the signed lease", "2026-12-18", thread: "t1")
        );
        Assert.Equal(["Send Ana the lease"], await sorter.Titles());
        var last = sorter.Activity.Entries[^1];
        Assert.Equal("succeeded", last.Status);
        Assert.Equal("Nothing was created. The planner already has this task.", last.Outcome);
        Assert.Contains(" task=", last.Target);

        // Another request, another stated date and a conversation whose ID only starts the same are all kept.
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort("task", "Call Tom on Friday", null, thread: "t1")
        );
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort("task", "Send Ana the lease", "2027-01-15", thread: "t1")
        );
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort("task", "Send Ana the lease", null, thread: "t12", from: "ana@example.test")
        );
        Assert.Equal(4, (await sorter.Titles()).Length);
    }

    [PlanningFact]
    public async Task RemindersInNewConversationsDoNotRepeatATask()
    {
        using var sorter = new Sorter(database);
        await sorter.Sort("task", "Pay the Hydro bill", "2026-12-28");
        Assert.Equal(
            TriageResult.Ignored,
            await sorter.Sort("task", "Pay Hydro electricity bill", "2026-12-28")
        );
        await sorter.Sort("task", "Schedule interview with Dana Lee (Example Corp)", "2026-12-18");
        sorter.Harness.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(
            TriageResult.Ignored,
            await sorter.Sort("task", "Schedule interview with Dana Lee at Example Corp", "2026-12-19")
        );
        Assert.Equal(2, (await sorter.Titles()).Length);

        // The next bill, another invoice number and the same words from somebody else are new.
        Assert.Equal(TriageResult.Created, await sorter.Sort("task", "Pay the Hydro bill", "2027-01-28"));
        await sorter.Sort("task", "Pay invoice 101", "2026-12-30");
        Assert.Equal(TriageResult.Created, await sorter.Sort("task", "Pay invoice 102", "2026-12-30"));
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort(
                "task",
                "Schedule interview with Dana Lee (Example Corp)",
                null,
                from: "other@example.test"
            )
        );
    }

    [PlanningFact]
    public async Task ACompletedTaskIsNotRepeatedByALateReminder()
    {
        using var sorter = new Sorter(database);
        await sorter.Sort("task", "Pay the Hydro bill", "2026-12-28");
        await using (var db = sorter.Harness.Db())
        {
            await db
                .Tasks.Where(row => row.UserId == sorter.Harness.User.UserId)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Completed, true));
        }
        Assert.Equal(TriageResult.Ignored, await sorter.Sort("task", "Pay the Hydro bill", "2026-12-28"));
    }

    [PlanningFact]
    public async Task AnEventIsNotRepeatedByAReminderOrByWhatGoogleAlreadyHolds()
    {
        var google = new FakeGoogle();
        google.AddEvent("invite", "Interview: Dana Lee");
        using var sorter = new Sorter(database, google);
        await sorter.Harness.Get<SyncEngine>().Run(default);

        // Google put the invitation in the calendar first.
        Assert.Equal(
            TriageResult.Ignored,
            await sorter.Sort("event", "Interview with Dana Lee", "2026-12-22", "15:00")
        );
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort("event", "Dentist visit", "2026-12-23", "09:00")
        );
        Assert.Equal(
            TriageResult.Ignored,
            await sorter.Sort("event", "Visit to dentist", "2026-12-23", "09:00")
        );
        Assert.Equal(TriageResult.Ignored, await sorter.Sort("event", "Dentist visit", "2026-12-23"));
        Assert.Equal(["Dentist visit", "Interview: Dana Lee"], await sorter.Titles(events: true));

        // Another time, and something else at the same time, are kept.
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort("event", "Dentist visit", "2026-12-23", "14:00")
        );
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort("event", "School concert", "2026-12-23", "09:00")
        );
    }

    [PlanningFact]
    public async Task AnInvitationThatReachesGoogleAfterTheEmailIsLinkedInsteadOfCreatedTwice()
    {
        var google = new FakeGoogle();
        using var sorter = new Sorter(database, google);
        Assert.Equal(
            TriageResult.Created,
            await sorter.Sort("event", "Interview with Dana Lee", "2026-12-22", "15:00")
        );
        google.AddEvent("invite", "Interview: Dana Lee");

        await sorter.Harness.Get<SyncEngine>().Run(default);
        await sorter.Harness.Get<SyncEngine>().Run(default);

        Assert.Equal(["Interview: Dana Lee"], await sorter.Titles(events: true));
        Assert.Equal("invite", Assert.Single(google.Events).Key);
        Assert.DoesNotContain(google.Created, item => item.StartsWith("event:", StringComparison.Ordinal));
    }

    // A second delivery of one message can reach the model again, which may choose other words, another language or
    // another time. The Message-ID stays the same.
    [PlanningFact]
    public async Task TheSameEmailNeverMakesASecondRecord()
    {
        var google = new FakeGoogle();
        using var sorter = new Sorter(database, google);
        await sorter.Sort("event", "Interview with Dana Lee", "2026-12-22", "15:00");
        await sorter.Sort("task", "Send Ana the lease", "2026-12-28");
        sorter.Again = "m1";
        Assert.Equal(
            TriageResult.Ignored,
            await sorter.Sort("event", "Conversa sobre a vaga", "2026-12-23", "09:00")
        );
        var last = sorter.Activity.Entries[^1];
        Assert.Equal(
            ("succeeded", "Nothing was created. The planner already has this event."),
            (last.Status, last.Outcome)
        );
        Assert.Matches("^primary event=[0-9a-f]{32}$", last.Target);

        // The copy that the sync makes at the provider changes nothing about it.
        await sorter.Harness.Get<SyncEngine>().Run(default);
        Assert.Equal(
            TriageResult.Ignored,
            await sorter.Sort("event", "Conversa sobre a vaga", "2026-12-23", "09:00")
        );
        sorter.Again = "m2";
        Assert.Equal(TriageResult.Ignored, await sorter.Sort("task", "Enviar o contrato", "2027-01-04"));
        Assert.Equal(["Interview with Dana Lee"], await sorter.Titles(events: true));
        Assert.Equal(["Send Ana the lease"], await sorter.Titles());
    }

    [Theory]
    [InlineData("Pay the Hydro bill", "Pay Hydro bill", true)]
    [InlineData("Enviar relatório à Ana", "Enviar o relatorio para Ana", true)]
    [InlineData("Pay invoice 101", "Pay invoice 102", false)]
    [InlineData("Call Ana", "Call Tom", false)]
    [InlineData("", "", false)]
    public void TitlesAreComparedByTheirWords(string one, string other, bool close) =>
        Assert.Equal(close, TitleMatch.Score(one, other) >= TitleMatch.Close);
}
