using System.Reflection;
using DayByDay.Memory.Business.Question.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Planning.Business.Overview.Abstractions;
using DayByDay.Planning.Business.Overview.Extensions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Overview;

// A service double that answers only the methods a test names. Any other call fails the test.
public class Stub<T> : DispatchProxy
    where T : class
{
    public Dictionary<string, Func<object?[], object?>> Answers { get; } = new(StringComparer.Ordinal);
    public List<string> Calls { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls.Add(targetMethod!.Name);
        return Answers.TryGetValue(targetMethod.Name, out var answer)
            ? answer(args ?? [])
            : throw new NotSupportedException(typeof(T).Name + "." + targetMethod.Name);
    }

    public static (T Service, Stub<T> Stub) Create()
    {
        var service = Create<T, Stub<T>>();
        return (service, (Stub<T>)(object)service);
    }
}

internal sealed class Clock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

// The real overview service on top of doubles for the five services it reads.
internal sealed class Overview
{
    public Stub<ITasksService> Tasks { get; }
    public Stub<ICalendarService> Calendar { get; }
    public Stub<IQuestionService> Questions { get; }
    public Stub<IMailboxService> Email { get; }
    public Stub<IActivityService> Activity { get; }
    public Clock Clock { get; }
    public IOverviewService Service { get; }

    public Overview(DateTimeOffset? now = null)
    {
        var tasks = Stub<ITasksService>.Create();
        var calendar = Stub<ICalendarService>.Create();
        var questions = Stub<IQuestionService>.Create();
        var email = Stub<IMailboxService>.Create();
        var activity = Stub<IActivityService>.Create();
        (Tasks, Calendar, Questions, Email, Activity) = (
            tasks.Stub,
            calendar.Stub,
            questions.Stub,
            email.Stub,
            activity.Stub
        );
        Clock = new(now ?? new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection();
        services.AddSingleton(tasks.Service);
        services.AddSingleton(calendar.Service);
        services.AddSingleton(questions.Service);
        services.AddSingleton(email.Service);
        services.AddSingleton(activity.Service);
        services.AddSingleton<TimeProvider>(Clock);
        services.AddOverviewBusiness();
        Service = services.BuildServiceProvider().GetRequiredService<IOverviewService>();
    }
}
