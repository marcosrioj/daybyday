using System.Security.Cryptography;
using DayByDay.Automation;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Common.Domain;
using DayByDay.Security;
using Xunit;

namespace DayByDay.Tests;

public sealed class DomainTests
{
    [Fact]
    public void UntimedRecurringTasksDoNotAcquireMidnight()
    {
        var task = new TaskItemDto(Guid.NewGuid(), "test", DueDate: new DateOnly(2028, 1, 31), Recurrence: "monthly");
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
        var item = new TaskItemDto(Guid.NewGuid(), "event", Kind: "event");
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
    [Theory]
    [InlineData("0 0 30 2 *")]
    [InlineData("invalid")]
    [InlineData("* * * * * *")]
    public void CronRejectsInvalidOrUnreachable(string value) => Assert.Throws<ApiErrorException>(() => Timeline.Preview(value, "UTC", DateTimeOffset.UnixEpoch));

    [Fact]
    public void DSTGapMovesToFirstValidMinuteAndFoldDoesNotDoubleFire()
    {
        var zone = "America/New_York";
        var spring = Timeline.Preview("30 2 * * *", zone, new(2025, 3, 9, 4, 0, 0, TimeSpan.Zero));
        Assert.Equal(new DateTimeOffset(2025, 3, 9, 7, 0, 0, TimeSpan.Zero), spring.First());
        var fall = Timeline.Preview("30 1 * * *", zone, new(2025, 11, 2, 4, 0, 0, TimeSpan.Zero));
        Assert.Equal(5, fall.Length);
        Assert.Equal(25, (fall[1] - fall[0]).TotalHours);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    [Fact]
    public void OnlyHumanActivityRenewsIdleAndAbsoluteDeadlineWins()
    {
        Clock clock = new();
        using var vault = new Vault(clock);
        var token = vault.Start(RandomNumberGenerator.GetBytes(32), 5);
        var lifetime = vault.Authorize(token);
        clock.Now = clock.Now.AddMinutes(4);
        vault.Authorize(token);
        vault.Authorize(null, true);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.False(vault.Active);
        Assert.True(lifetime.IsCancellationRequested);
        var other = vault.Start(RandomNumberGenerator.GetBytes(32), 5);
        Assert.Throws<ApiErrorException>(() => vault.Authorize(token));
        for (int i = 1; i <= 119; i++)
        {
            clock.Now = clock.Now.AddMinutes(4);
            vault.Authorize(other, activity: true);
        }
        clock.Now = clock.Now.AddMinutes(4);
        Assert.False(vault.Active);
    }
    [Fact]
    public void CipherBindsPurposeRecordAndRevision()
    {
        using var vault = new Vault(TimeProvider.System);
        var key = RandomNumberGenerator.GetBytes(32);
        vault.Start(key, 5);
        var bytes = vault.Encrypt("item/X/1", "private");
        Assert.NotEqual(bytes, vault.Encrypt("item/X/1", "private"));
        foreach (var purpose in new[] { "item/Y/1", "item/X/2", "history/X/1" })
            Assert.ThrowsAny<CryptographicException>(() => vault.Decrypt<string>(purpose, bytes));
        bytes[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => vault.Decrypt<string>("item/X/1", bytes));
        vault.Lock();
        Assert.Throws<ApiErrorException>(() => vault.Encrypt("item/X/1", "private"));
    }
}
