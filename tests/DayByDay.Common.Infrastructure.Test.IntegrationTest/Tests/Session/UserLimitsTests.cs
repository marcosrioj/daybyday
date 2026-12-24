using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// Open sign-up is bounded: every user, an admin included, may keep only so many questions, tasks and events. A user over
// a limit still reads, edits and deletes. Each test makes its own people on the shared database.
[Collection("planning")]
public sealed class UserLimitsTests(PlanningDatabase database)
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static int made;

    // Each request asks for something else, because the same request twice makes one record.
    private static string Title(string kind) => $"{kind} {Interlocked.Increment(ref made)}";

    private static TaskCreateRequestDto Task() => new("@default", Title("Task"), "", null, false);

    private static CalendarCreateRequestDto Event() =>
        new(Guid.NewGuid().ToString("N"), Title("Event"), "", "UTC", DueDate: new DateOnly(2026, 12, 22));

    private ServiceProvider Questions(Guid user, UserLimits limits) =>
        new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IChangeLog>(new PlanningChangeLog())
            .AddSingleton<ICurrentUser>(new TestUser(user))
            .AddSingleton<IUserKeys>(TestKeys.Encrypted)
            .AddQuestionBusiness()
            .AddSingleton(limits)
            .BuildServiceProvider();

    [Fact]
    public void LimitsComeFromTheEnvironmentAndATypoKeepsTheDefault()
    {
        var defaults = UserLimits.From(_ => null);
        Assert.Equal(
            (
                UserLimits.DefaultQuestions,
                UserLimits.DefaultTasks,
                UserLimits.DefaultEvents,
                UserLimits.DefaultBackups
            ),
            (defaults.Questions, defaults.Tasks, defaults.Events, defaults.Backups)
        );
        var set = UserLimits.From(name =>
            name switch
            {
                "ENV_USER_QUESTIONS" => "0",
                "ENV_USER_TASKS" => "50",
                "ENV_USER_EVENTS" => "-1",
                "ENV_USER_BACKUPS" => "many",
                _ => null,
            }
        );
        Assert.Equal(
            (0, 50, UserLimits.DefaultEvents, UserLimits.DefaultBackups),
            (set.Questions, set.Tasks, set.Events, set.Backups)
        );

        var open = UserOptions.From(_ => null);
        Assert.Equal((true, 0, 0), (open.SignupOpen, open.MaxUsers, open.SignupsPerHour));
        var tuned = UserOptions.From(name =>
            name switch
            {
                "ENV_SIGNUP" => "0",
                "ENV_MAX_USERS" => "40",
                "ENV_SIGNUPS_PER_HOUR" => "3",
                _ => null,
            }
        );
        Assert.Equal((false, 40, 3), (tuned.SignupOpen, tuned.MaxUsers, tuned.SignupsPerHour));
        Assert.Equal(0, UserOptions.From(name => name == "ENV_MAX_USERS" ? "lots" : null).MaxUsers);
    }

    [PlanningFact]
    public async Task AUserStopsAtTheirQuestionLimitAndDeletingFreesAPlace()
    {
        await using var services = Questions(Guid.NewGuid(), new UserLimits { Questions = 2 });
        using var scope = services.CreateScope();
        var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
        await questions.Create(new("One?", null, []), "web", None);
        var second = await questions.Create(new("Two?", null, []), "web", None);
        var full = await Assert.ThrowsAsync<ApiErrorException>(() =>
            questions.Create(new("Three?", null, []), "web", None)
        );
        Assert.Equal(("question_limit", 409), (full.Message, full.Status));

        // Reading and deleting still work, and a deletion frees a place.
        Assert.Equal(2, (await questions.List(null, null, false, 0, 10, None)).Total);
        await questions.Delete(second, 1, None);
        await questions.Create(new("Three?", null, []), "web", None);
    }

    [PlanningFact]
    public async Task ZeroRemovesTheQuestionLimit()
    {
        await using var services = Questions(Guid.NewGuid(), new UserLimits { Questions = 0 });
        using var scope = services.CreateScope();
        var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
        for (var i = 0; i < 3; i++)
        {
            await questions.Create(new($"Question {i}?", null, []), "web", None);
        }
    }

    [PlanningFact]
    public async Task AUserStopsAtTheirTaskAndEventLimitsAndEachUserCountsOwnRows()
    {
        var limits = new UserLimits { Tasks = 2, Events = 2 };
        using var alice = new PlanningHarness(database.Source!, configure: s => s.AddSingleton(limits));
        using var bob = new PlanningHarness(database.Source!, configure: s => s.AddSingleton(limits));
        await alice.Tasks.Create(Task(), None);
        var second = await alice.Tasks.Find(await alice.Tasks.Create(Task(), None), None);
        var tasks = await Assert.ThrowsAsync<ApiErrorException>(() => alice.Tasks.Create(Task(), None));
        Assert.Equal(("task_limit", 409), (tasks.Message, tasks.Status));
        // Another user is not held back by Alice's rows.
        await bob.Tasks.Create(Task(), None);
        // Deleting frees a place.
        await alice.Tasks.Delete(second.Id, second.ListId, second.Etag, None);
        await alice.Tasks.Create(Task(), None);

        await alice.Calendar.Create(Event(), None);
        await alice.Calendar.Create(Event(), None);
        var events = await Assert.ThrowsAsync<ApiErrorException>(() => alice.Calendar.Create(Event(), None));
        Assert.Equal(("event_limit", 409), (events.Message, events.Status));
        // A retry of an event that exists is not a new event.
        var again = Event();
        await bob.Calendar.Create(again, None);
        Assert.Equal(again.Id, await bob.Calendar.Create(again, None));
        await bob.Calendar.Create(Event(), None);
    }
}
