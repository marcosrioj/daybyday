namespace DayByDay.Security.Common.Domain;

// What one member may keep, so open sign-up cannot fill the owner's disk. The owner is never limited, and 0 removes a
// limit. A member over a limit can still read, edit and delete. Only creating more is refused.
public sealed class MemberLimits
{
    public const int DefaultQuestions = 10_000;
    public const int DefaultTasks = 20_000;
    public const int DefaultEvents = 20_000;
    public const int DefaultBackups = 10;

    public int Questions { get; init; } = DefaultQuestions;

    public int Tasks { get; init; } = DefaultTasks;

    public int Events { get; init; } = DefaultEvents;

    public int Backups { get; init; } = DefaultBackups;

    public static MemberLimits FromEnvironment() => From(Environment.GetEnvironmentVariable);

    public static MemberLimits From(Func<string, string?> read) =>
        new()
        {
            Questions = Count(read("DAY_MEMBER_QUESTIONS"), DefaultQuestions),
            Tasks = Count(read("DAY_MEMBER_TASKS"), DefaultTasks),
            Events = Count(read("DAY_MEMBER_EVENTS"), DefaultEvents),
            Backups = Count(read("DAY_MEMBER_BACKUPS"), DefaultBackups),
        };

    // A missing, malformed or negative value keeps the default, so a typo never removes a limit.
    private static int Count(string? text, int fallback) =>
        int.TryParse(text, out var value) && value is >= 0 and <= 10_000_000 ? value : fallback;
}
