namespace DayByDay.Security.Common.Domain;

// Every variable the owner can change in Admin, in the order the page shows them. The default here is the built-in
// value. An environment variable of the same name seeds the value when nothing is saved, and a saved value wins.
// Host settings that need a restart or a new tunnel (the browser and machine hostnames, ports and storage keys)
// are not variables: Admin shows them read-only.
public static class Variables
{
    public const string Signup = "DAY_SIGNUP";
    public const string MaxMembers = "DAY_MAX_MEMBERS";
    public const string SignupsPerHour = "DAY_SIGNUPS_PER_HOUR";
    public const string MemberQuestions = "DAY_MEMBER_QUESTIONS";
    public const string MemberTasks = "DAY_MEMBER_TASKS";
    public const string MemberEvents = "DAY_MEMBER_EVENTS";
    public const string MemberBackups = "DAY_MEMBER_BACKUPS";
    public const string OAuth = "DAY_OAUTH";
    public const string McpStaticKey = "DAY_MCP_STATIC_KEY";
    public const string Sync = "DAY_SYNC";
    public const string SyncWebhook = "DAY_SYNC_WEBHOOK";
    public const string SyncPollMinutes = "DAY_SYNC_POLL_MINUTES";
    public const string SyncParallel = "DAY_SYNC_PARALLEL";

    public const string SignupGroup = "Sign-up";
    public const string LimitsGroup = "Member limits";
    public const string AssistantsGroup = "Assistant access";
    public const string SyncGroup = "Google sync";

    public static readonly IReadOnlyList<VariableDefinition> All =
    [
        new(
            Signup,
            SignupGroup,
            VariableKind.Flag,
            "1",
            "Any Google account with a verified email may create a member account. Turn it off to close sign-up."
        ),
        new(
            MaxMembers,
            SignupGroup,
            VariableKind.Count,
            "25",
            "The most members the installation holds. 0 removes the limit. Disabled members still count.",
            0,
            100_000
        ),
        new(
            SignupsPerHour,
            SignupGroup,
            VariableKind.Count,
            "10",
            "The most accounts that may be created in one hour. 0 removes the limit.",
            0,
            100_000
        ),
        new(
            MemberQuestions,
            LimitsGroup,
            VariableKind.Count,
            "10000",
            "Questions each member may keep. 0 removes the limit. The owner is never limited.",
            0,
            10_000_000
        ),
        new(
            MemberTasks,
            LimitsGroup,
            VariableKind.Count,
            "20000",
            "Tasks each member may keep. 0 removes the limit.",
            0,
            10_000_000
        ),
        new(
            MemberEvents,
            LimitsGroup,
            VariableKind.Count,
            "20000",
            "Events each member may keep. 0 removes the limit.",
            0,
            10_000_000
        ),
        new(
            MemberBackups,
            LimitsGroup,
            VariableKind.Count,
            "10",
            "Backup archives each member may keep. 0 removes the limit. The owner may keep 100.",
            0,
            10_000_000
        ),
        new(
            OAuth,
            AssistantsGroup,
            VariableKind.Flag,
            "1",
            "Assistants may sign in with OAuth. Turn it off to close the OAuth routes and end new sign-ins."
        ),
        new(
            McpStaticKey,
            AssistantsGroup,
            VariableKind.Flag,
            "1",
            "The static MCP key works. Turn it off to accept OAuth tokens only."
        ),
        new(
            Sync,
            SyncGroup,
            VariableKind.Flag,
            "1",
            "Two-way Google sync runs for every user who connected Google. Turn it off to stop all sync runs."
        ),
        new(
            SyncWebhook,
            SyncGroup,
            VariableKind.Address,
            "",
            "The public https address of the calendar notification route. Empty means Google is polled.",
            RequiredPath: "/api/planning/sync/notify"
        ),
        new(
            SyncPollMinutes,
            SyncGroup,
            VariableKind.Count,
            "15",
            "Minutes between reads of Google when nothing arrives (1 to 1,440).",
            1,
            1_440,
            Clamp: true
        ),
        new(
            SyncParallel,
            SyncGroup,
            VariableKind.Count,
            "4",
            "How many users sync at the same time (1 to 32). They share the owner's one Google client and quota.",
            1,
            32,
            Clamp: true
        ),
    ];

    public static VariableDefinition? Find(string? name) =>
        All.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal));
}
