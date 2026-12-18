using DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;
using DayByDay.Planning.Common.Domain.Models;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.TaskItem;

public sealed class TaskRulesTests
{
    [Fact]
    public void UntimedRecurringTasksDoNotAcquireMidnight()
    {
        var task = new TaskItemContent(
            Guid.NewGuid(),
            "test",
            DueDate: new DateOnly(2028, 1, 31),
            Recurrence: "monthly"
        );
        var next = TaskRules.Next(task, task with { Completed = true });
        Assert.NotNull(next);
        Assert.Null(next.StartUtc);
        Assert.Equal(new DateOnly(2028, 2, 29), next.DueDate);
        Assert.NotEqual(task.Id, next.Id);
        Assert.Null(TaskRules.Next(task, task with { Completed = true, Archived = true }));
    }

    [Fact]
    public void OnlyCompletingAnActiveRecurringTaskWithADueDateCreatesTheNextOccurrence()
    {
        var start = new DateTimeOffset(2026, 12, 18, 16, 0, 0, TimeSpan.Zero);
        var original = new TaskItemContent(
            Guid.NewGuid(),
            "Water plants",
            DueDate: new DateOnly(2026, 12, 18),
            StartUtc: start,
            EndUtc: start.AddHours(1),
            Recurrence: "weekly",
            Version: 2
        );
        var completed = original with { Completed = true };
        var next = TaskRules.Next(original, completed);

        Assert.NotNull(next);
        Assert.Equal(original.DueDate?.AddDays(7), next.DueDate);
        Assert.Equal(original.StartUtc?.AddDays(7), next.StartUtc);
        Assert.Equal(original.EndUtc?.AddDays(7), next.EndUtc);
        Assert.False(next.Completed);
        Assert.Equal(1, next.Version);
        Assert.Null(TaskRules.Next(original, original));
        Assert.Null(TaskRules.Next(completed, completed));
        Assert.Null(TaskRules.Next(original, completed with { Recurrence = "none" }));
        Assert.Null(TaskRules.Next(original, completed with { DueDate = null }));
        Assert.Null(TaskRules.Next(original, completed with { Kind = "event" }));
    }

    [Fact]
    public void TextLimitsIncludeTheLastAllowedCharacter()
    {
        var item = new TaskItemContent(
            Guid.NewGuid(),
            new string('a', 240),
            Description: new string('b', 10_000),
            ListName: new string('c', 80),
            Tags: new string('d', 256)
        );

        Assert.True(TaskRules.Valid(item));
        Assert.False(TaskRules.Valid(item with { Title = " " }));
        Assert.False(TaskRules.Valid(item with { Title = item.Title + "x" }));
        Assert.False(TaskRules.Valid(item with { Description = item.Description + "x" }));
        Assert.False(TaskRules.Valid(item with { ListName = item.ListName + "x" }));
        Assert.False(TaskRules.Valid(item with { Tags = item.Tags + "x" }));
    }

    [Fact]
    public void ATaskEndRequiresAnEarlierStart()
    {
        var item = new TaskItemContent(Guid.NewGuid(), "Schedule a workshop");
        var now = DateTimeOffset.UnixEpoch;
        Assert.False(TaskRules.Valid(item with { StartUtc = now, EndUtc = now }));
        Assert.False(TaskRules.Valid(item with { EndUtc = now, DueDate = new DateOnly(2026, 1, 12) }));
        Assert.True(TaskRules.Valid(item with { StartUtc = now, EndUtc = now.AddHours(1) }));
        Assert.True(TaskRules.Valid(item with { DueDate = new DateOnly(2026, 1, 12) }));
    }

    [Fact]
    public void OnlySupportedKindsPrioritiesAndRecurrencesAreValid()
    {
        var item = new TaskItemContent(Guid.NewGuid(), "Read");

        Assert.True(TaskRules.Valid(item));
        Assert.True(TaskRules.Valid(item with { Priority = 3 }));
        Assert.False(TaskRules.Valid(item with { Kind = "note" }));
        Assert.False(TaskRules.Valid(item with { Kind = "event", DueDate = new DateOnly(2026, 1, 12) }));
        Assert.False(TaskRules.Valid(item with { Kind = "shell" }));
        Assert.False(TaskRules.Valid(item with { Priority = 4 }));
        Assert.False(TaskRules.Valid(item with { Priority = -1 }));
        Assert.False(TaskRules.Valid(item with { Recurrence = "unknown" }));
    }
}
