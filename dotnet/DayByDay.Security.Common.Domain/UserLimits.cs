namespace DayByDay.Security.Common.Domain;

// What one user may keep, so open sign-up cannot fill the installation's storage. The limits are the same for everyone
// and 0 removes one. A user over a limit can still read, edit and delete. Only creating more is refused. The values are
// the variables an admin sets and are read every time, so a change applies to the next request. A test can set a value
// directly instead.
public sealed class UserLimits(IVariables? variables = null)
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
        get => questions ?? source.Count(Variables.UserQuestions);
        init => questions = value;
    }

    public int Tasks
    {
        get => tasks ?? source.Count(Variables.UserTasks);
        init => tasks = value;
    }

    public int Events
    {
        get => events ?? source.Count(Variables.UserEvents);
        init => events = value;
    }

    public int Backups
    {
        get => backups ?? source.Count(Variables.UserBackups);
        init => backups = value;
    }

    // Limits read from a custom environment, so a test can show how a typo is handled.
    public static UserLimits From(Func<string, string?> read) => new(new EnvironmentVariables(read));
}
