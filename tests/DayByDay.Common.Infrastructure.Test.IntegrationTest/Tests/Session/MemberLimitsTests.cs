using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// Open sign-up is bounded: a member may keep only so many questions, tasks and events, and the owner is never limited.
// A member over a limit still reads, edits and deletes. Each test makes its own people on the shared database.
[Collection("planning")]
public sealed class MemberLimitsTests(PlanningDatabase database)
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static GoogleTaskCreateRequestDto Task() => new("@default", "A task", "", null, false);

    private static CalendarCreateRequestDto Event() =>
        new(Guid.NewGuid().ToString("N"), "An event", "", "UTC", DueDate: new DateOnly(2026, 12, 22));

    private ServiceProvider Questions(Guid user, MemberLimits limits) =>
        new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IChangeLog>(new PlanningChangeLog())
            .AddSingleton<ICurrentUser>(new TestUser(user))
            .AddQuestionBusiness()
            .AddSingleton(limits)
            .BuildServiceProvider();

    [Fact]
    public void LimitsComeFromTheEnvironmentAndATypoKeepsTheDefault()
    {
        var defaults = MemberLimits.From(_ => null);
        Assert.Equal(
            (
                MemberLimits.DefaultQuestions,
                MemberLimits.DefaultTasks,
                MemberLimits.DefaultEvents,
                MemberLimits.DefaultBackups
            ),
            (defaults.Questions, defaults.Tasks, defaults.Events, defaults.Backups)
        );
        var set = MemberLimits.From(name =>
            name switch
            {
                "DAY_MEMBER_QUESTIONS" => "0",
                "DAY_MEMBER_TASKS" => "50",
                "DAY_MEMBER_EVENTS" => "-1",
                "DAY_MEMBER_BACKUPS" => "many",
                _ => null,
            }
        );
        Assert.Equal(
            (0, 50, MemberLimits.DefaultEvents, MemberLimits.DefaultBackups),
            (set.Questions, set.Tasks, set.Events, set.Backups)
        );

        var open = UserOptions.From(_ => null);
        Assert.Equal(
            (true, UserOptions.DefaultMaxMembers, UserOptions.DefaultSignupsPerHour),
            (open.SignupOpen, open.MaxMembers, open.SignupsPerHour)
        );
        var tuned = UserOptions.From(name =>
            name switch
            {
                "DAY_SIGNUP" => "0",
                "DAY_MAX_MEMBERS" => "0",
                "DAY_SIGNUPS_PER_HOUR" => "3",
                _ => null,
            }
        );
        Assert.Equal((false, 0, 3), (tuned.SignupOpen, tuned.MaxMembers, tuned.SignupsPerHour));
        Assert.Equal(
            UserOptions.DefaultMaxMembers,
            UserOptions.From(name => name == "DAY_MAX_MEMBERS" ? "lots" : null).MaxMembers
        );
    }

    [PlanningFact]
    public async Task AMemberStopsAtTheirQuestionLimitAndDeletingFreesAPlace()
    {
        await using var services = Questions(Guid.NewGuid(), new MemberLimits { Questions = 2 });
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
    public async Task TheOwnerHasNoQuestionLimitAndZeroRemovesIt()
    {
        foreach (var user in new[] { OwnerUser.OwnerId, Guid.NewGuid() })
        {
            var limits = new MemberLimits { Questions = user == OwnerUser.OwnerId ? 1 : 0 };
            await using var services = Questions(user, limits);
            using var scope = services.CreateScope();
            var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
            for (var i = 0; i < 3; i++)
            {
                await questions.Create(new($"Question {i} {Guid.NewGuid():N}", null, []), "web", None);
            }
        }
    }

    [PlanningFact]
    public async Task AMemberStopsAtTheirTaskAndEventLimitsAndEachMemberCountsOwnRows()
    {
        var limits = new MemberLimits { Tasks = 2, Events = 2 };
        using var alice = new PlanningHarness(database.Source!, configure: s => s.AddSingleton(limits));
        using var bob = new PlanningHarness(database.Source!, configure: s => s.AddSingleton(limits));
        await alice.Tasks.Create(Task(), None);
        var second = await alice.Tasks.Find(await alice.Tasks.Create(Task(), None), None);
        var tasks = await Assert.ThrowsAsync<ApiErrorException>(() => alice.Tasks.Create(Task(), None));
        Assert.Equal(("task_limit", 409), (tasks.Message, tasks.Status));
        // Another member is not held back by Alice's rows.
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

    [PlanningFact]
    public async Task TheOwnerKeepsCreatingTasksAndEventsPastAnyLimit()
    {
        var limits = new MemberLimits { Tasks = 1, Events = 1 };
        using var owner = new PlanningHarness(database.Source!, OwnerUser.OwnerId, configure: s =>
            s.AddSingleton(limits)
        );
        for (var i = 0; i < 3; i++)
        {
            await owner.Tasks.Create(Task(), None);
            await owner.Calendar.Create(Event(), None);
        }
    }
}
