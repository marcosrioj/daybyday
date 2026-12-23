using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Mail.Business.Message.Commands.SortMail;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// Sorts one message through the mail handlers, over the planner, the model and the activity log of a test.
internal sealed class MailSorter(
    IOpenAiService openai,
    ITasksService tasks,
    ICalendarService calendar,
    OperationContext operations,
    IActivityService activity,
    MailStore store,
    TimeProvider clock
)
{
    public async Task<TriageResult> Handle(
        MailSession access,
        string id,
        MailState settings,
        CancellationToken ct
    )
    {
        await using var services = new ServiceCollection()
            .AddMediatR(config => config.RegisterServicesFromAssemblyContaining<SortMailCommandHandler>())
            .AddSingleton(openai)
            .AddSingleton(tasks)
            .AddSingleton(calendar)
            .AddSingleton(operations)
            .AddSingleton(activity)
            .AddSingleton(store)
            .AddSingleton(clock)
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        return await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send(new SortMailCommand(access, id, settings), ct);
    }
}
