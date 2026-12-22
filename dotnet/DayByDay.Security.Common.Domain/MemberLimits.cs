namespace DayByDay.Security.Common.Domain;

// What one member may keep, so open sign-up cannot fill the owner's disk. The owner is never limited, and 0 removes a
// limit. A member over a limit can still read, edit and delete. Only creating more is refused. The values are the
// variables the owner sets in Admin and are read every time, so a change applies to the next request. A test can set a
// value directly instead.
public sealed class MemberLimits(IVariables? variables = null)
{
    public const int DefaultQuestions = 10_000;
    public const int DefaultTasks = 20_000;
    public const int DefaultEvents = 20_000;
    public const int DefaultBackups = 10;

    private readonly IVariables source = variables ?? EnvironmentVariables.Default;
    private int? questions;
    private int? tasks;
    private int? events;
    private int? backups;

    public int Questions
    {
        get => questions ?? source.Count(Variables.MemberQuestions);
        init => questions = value;
    }

    public int Tasks
    {
        get => tasks ?? source.Count(Variables.MemberTasks);
        init => tasks = value;
    }

    public int Events
    {
        get => events ?? source.Count(Variables.MemberEvents);
        init => events = value;
    }

    public int Backups
    {
        get => backups ?? source.Count(Variables.MemberBackups);
        init => backups = value;
    }

    public static MemberLimits FromEnvironment() => new();

    // Limits read from a custom environment, so a test can show how a typo is handled.
    public static MemberLimits From(Func<string, string?> read) => new(new EnvironmentVariables(read));
}
