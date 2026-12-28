namespace DayByDay.Security.Common.Domain;

// Every variable an admin can change, in the order the page shows them. The default here is the built-in
// value. An environment variable of the same name seeds the value when nothing is saved, and a saved value wins.
// Host settings that need a restart or a new tunnel (the browser and machine hostnames, ports and storage keys)
// are not variables: Admin shows them read-only.
public static class Variables
{
    public const string Signup = "ENV_SIGNUP";
    public const string MaxUsers = "ENV_MAX_USERS";
    public const string SignupsPerHour = "ENV_SIGNUPS_PER_HOUR";
    public const string UserQuestions = "ENV_USER_QUESTIONS";
    public const string UserTasks = "ENV_USER_TASKS";
    public const string UserEvents = "ENV_USER_EVENTS";
    public const string UserBackups = "ENV_USER_BACKUPS";
    public const string MailFiles = "ENV_MAIL_FILES";
    public const string MailFilesMib = "ENV_MAIL_FILES_MIB";
    public const string OAuth = "ENV_OAUTH";
    public const string Sync = "ENV_SYNC";
    public const string SyncWebhook = "ENV_SYNC_WEBHOOK";
    public const string SyncPollMinutes = "ENV_SYNC_POLL_MINUTES";
    public const string SyncParallel = "ENV_SYNC_PARALLEL";
    public const string GmailTopic = "ENV_GMAIL_TOPIC";
    public const string GmailSubscription = "ENV_GMAIL_SUBSCRIPTION";
    public const string GmailServiceAccount = "ENV_GMAIL_SERVICE_ACCOUNT";
    public const string OpenAiModel = "ENV_OPENAI_MODEL";
    public const string OpenAiReasoning = "ENV_OPENAI_REASONING";

    public const string SignupGroup = "Sign-up";
    public const string LimitsGroup = "User limits";
    public const string MailGroup = "Email attachments";
    public const string AssistantsGroup = "Assistant access";
    public const string SyncGroup = "Task and calendar sync";
    public const string GmailGroup = "Gmail notifications";
    public const string OpenAiGroup = "OpenAI";

    public static readonly IReadOnlyList<VariableDefinition> All =
    [
        new(
            Signup,
            SignupGroup,
            VariableKind.Flag,
            "1",
            "Anyone who signs in with a verified email gets an account. Turn it off to close sign-up."
        ),
        new(
            MaxUsers,
            SignupGroup,
            VariableKind.Count,
            "0",
            "The most accounts the installation holds. 0 means no limit. Disabled accounts still count.",
            0,
            100_000
        ),
        new(
            SignupsPerHour,
            SignupGroup,
            VariableKind.Count,
            "0",
            "The most accounts that may be created in one hour. 0 means no limit.",
            0,
            100_000
        ),
        new(
            UserQuestions,
            LimitsGroup,
            VariableKind.Count,
            "10000",
            "Questions each user may keep. 0 removes the limit.",
            0,
            10_000_000
        ),
        new(
            UserTasks,
            LimitsGroup,
            VariableKind.Count,
            "20000",
            "Tasks each user may keep. 0 removes the limit.",
            0,
            10_000_000
        ),
        new(
            UserEvents,
            LimitsGroup,
            VariableKind.Count,
            "20000",
            "Events each user may keep. 0 removes the limit.",
            0,
            10_000_000
        ),
        new(
            UserBackups,
            LimitsGroup,
            VariableKind.Count,
            "10",
            "Backup archives each user may keep (at most 100). 0 means 100.",
            0,
            10_000_000
        ),
        new(
            MailFiles,
            MailGroup,
            VariableKind.Count,
            "10",
            "The most files one email or draft carries (1 to 50).",
            1,
            50,
            Clamp: true
        ),
        new(
            MailFilesMib,
            MailGroup,
            VariableKind.Count,
            "10",
            "The most MiB the files of one email or draft hold together (1 to 17). Gmail refuses larger messages.",
            1,
            17,
            Clamp: true
        ),
        new(
            OAuth,
            AssistantsGroup,
            VariableKind.Flag,
            "1",
            "Assistants may sign in with OAuth. Turn it off to close the OAuth routes and end new sign-ins."
        ),
        new(
            Sync,
            SyncGroup,
            VariableKind.Flag,
            "1",
            "Two-way sync runs for every user who connected an account. Turn it off to stop all sync runs."
        ),
        new(
            SyncWebhook,
            SyncGroup,
            VariableKind.Address,
            "",
            "The public https address of the calendar notification route. Empty means providers are polled.",
            RequiredPath: "/api/planning/sync/notify"
        ),
        new(
            SyncPollMinutes,
            SyncGroup,
            VariableKind.Count,
            "15",
            "Minutes between reads of a connected account when nothing arrives (1 to 1,440).",
            1,
            1_440,
            Clamp: true
        ),
        new(
            SyncParallel,
            SyncGroup,
            VariableKind.Count,
            "4",
            "How many users sync at the same time (1 to 32). They share one client and quota at each provider.",
            1,
            32,
            Clamp: true
        ),
        new(
            GmailTopic,
            GmailGroup,
            VariableKind.Name,
            "",
            "The Pub/Sub topic Gmail publishes to, as projects/<project>/topics/<topic>. Empty turns new mail alerts off.",
            Pattern: @"projects/[a-z][a-z0-9-]{4,28}[a-z0-9]/topics/[A-Za-z][A-Za-z0-9._~+%-]{2,254}"
        ),
        new(
            GmailSubscription,
            GmailGroup,
            VariableKind.Name,
            "",
            "The push subscription of that topic, as projects/<project>/subscriptions/<subscription>.",
            Pattern: @"projects/[a-z][a-z0-9-]{4,28}[a-z0-9]/subscriptions/[A-Za-z][A-Za-z0-9._~+%-]{2,254}"
        ),
        new(
            GmailServiceAccount,
            GmailGroup,
            VariableKind.Name,
            "",
            "The service account that signs each notification, as name@project.iam.gserviceaccount.com.",
            Pattern: @"[a-z][a-z0-9-]{4,28}[a-z0-9]@[a-z][a-z0-9-]{4,28}[a-z0-9]\.iam\.gserviceaccount\.com"
        ),
        new(
            OpenAiModel,
            OpenAiGroup,
            VariableKind.Name,
            "",
            "The OpenAI model that sorts email for everyone. The project of the key must allow it.",
            Pattern: "[A-Za-z0-9._:-]{1,128}",
            // An empty model would stop sorting for everyone. Reset goes back to the environment's.
            Required: true
        ),
        new(
            OpenAiReasoning,
            OpenAiGroup,
            VariableKind.Choice,
            "",
            "How much the model reasons about each email. A higher level is slower and costs more, and not every model accepts every level.",
            // Execution modes such as ultra and persistent are not fixed efforts for one request.
            Choices: ["", "none", "minimal", "low", "medium", "high", "xhigh", "max"]
        ),
    ];

    public static VariableDefinition? Find(string? name) =>
        All.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal));
}
