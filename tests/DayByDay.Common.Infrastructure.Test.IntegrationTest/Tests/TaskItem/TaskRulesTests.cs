using DayByDay.Planning.Common.Domain.Models;
using DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.TaskItem;

public sealed class TaskRulesTests
{
    [Fact]
    public void UntimedRecurringTasksDoNotAcquireMidnight()
    {
        var task = new TaskItemContent(Guid.NewGuid(), "test", DueDate: new DateOnly(2028, 1, 31), Recurrence: "monthly");
        var next = TaskRules.Next(task, task with
        {
            Completed = true
        });
        Assert.NotNull(next);
        Assert.Null(next.StartUtc);
        Assert.Equal(new DateOnly(2028, 2, 29), next.DueDate);
        Assert.NotEqual(task.Id, next.Id);
        Assert.Null(TaskRules.Next(task, task with
        {
            Completed = true,
            Archived = true
        }));
    }
    [Fact]
    public void TimeRules()
    {
        var item = new TaskItemContent(Guid.NewGuid(), "event", Kind: "event");
        Assert.False(TaskRules.Valid(item));
        var now = DateTimeOffset.UnixEpoch;
        Assert.False(TaskRules.Valid(item with
        {
            StartUtc = now,
            EndUtc = now
        }));
        Assert.True(TaskRules.Valid(item with
        {
            DueDate = new DateOnly(2026, 1, 12)
        }));
        Assert.False(TaskRules.Valid(item with
        {
            Kind = "shell"
        }));
    }
}
