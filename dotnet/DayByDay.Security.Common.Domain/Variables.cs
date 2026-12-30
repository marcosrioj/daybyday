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
    public const string EmailFiles = "ENV_MAIL_FILES";
    public const string EmailFilesMib = "ENV_MAIL_FILES_MIB";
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
    public const string OpenAiSmsModel = "ENV_OPENAI_SMS_MODEL";
    public const string OpenAiSmsReasoning = "ENV_OPENAI_SMS_REASONING";
    public const string OpenAiRepliesDaily = "ENV_OPENAI_REPLIES_DAILY";
    public const string OpenAiSortingDaily = "ENV_OPENAI_SORTING_DAILY";
    public const string OpenAiSmsSortingDaily = "ENV_OPENAI_SMS_SORTING_DAILY";
    public const string OpenAiSenderDaily = "ENV_OPENAI_SENDER_DAILY";
    public const string SmsMode = "ENV_SMS_MODE";
    public const string SmsStop = "ENV_SMS_STOP";
    public const string SmsLiveReminders = "ENV_SMS_LIVE_REMINDERS";
    public const string SmsLiveActions = "ENV_SMS_LIVE_ACTIONS";
    public const string SmsLiveParticipants = "ENV_SMS_LIVE_PARTICIPANTS";
    public const string SmsLiveReplies = "ENV_SMS_LIVE_REPLIES";
    public const string SmsLiveResponsibility = "ENV_SMS_LIVE_RESPONSIBILITY";
    public const string SmsVerifyService = "ENV_SMS_VERIFY_SERVICE";
    public const string SmsCountries = "ENV_SMS_COUNTRIES";
    public const string SmsUseCases = "ENV_SMS_USE_CASES";
    public const string SmsBudget = "ENV_SMS_BUDGET";
    public const string SmsCurrency = "ENV_SMS_CURRENCY";
    public const string SmsPriceOut = "ENV_SMS_PRICE_OUT";
    public const string SmsPriceCarrier = "ENV_SMS_PRICE_CARRIER";
    public const string SmsPriceIn = "ENV_SMS_PRICE_IN";
    public const string SmsPriceNumber = "ENV_SMS_PRICE_NUMBER";
    public const string SmsPriceVerify = "ENV_SMS_PRICE_VERIFY";
    public const string SmsUserDaily = "ENV_SMS_USER_DAILY";
    public const string SmsRecipientDaily = "ENV_SMS_RECIPIENT_DAILY";
    public const string SmsVerifyDaily = "ENV_SMS_VERIFY_DAILY";
    public const string SmsValidMinutes = "ENV_SMS_VALID_MINUTES";
    public const string SmsKeepDays = "ENV_SMS_KEEP_DAYS";
    public const string SmsQuarantineDays = "ENV_SMS_QUARANTINE_DAYS";

    // A reasoning level that leaves the choice to the model, where an empty one means something else.
    public const string ModelDecides = "default";

    public const string SignupGroup = "Sign-up";
    public const string LimitsGroup = "User limits";
    public const string MailGroup = "Email attachments";
    public const string AssistantsGroup = "Assistant access";
    public const string SyncGroup = "Task and calendar sync";
    public const string GmailGroup = "Gmail notifications";
    public const string OpenAiGroup = "OpenAI";
    public const string SmsGroup = "Text messages";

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
            EmailFiles,
            MailGroup,
            VariableKind.Count,
            "10",
            "The most files one email or draft carries (1 to 50).",
            1,
            50,
            Clamp: true
        ),
        new(
            EmailFilesMib,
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
            "The OpenAI model that reads and sorts messages for the people who turn that on. The project of the key must allow it.",
            Pattern: "[A-Za-z0-9._:-]{1,128}",
            // An empty model would stop all of it for everyone. Reset goes back to the environment's.
            Required: true
        ),
        new(
            OpenAiReasoning,
            OpenAiGroup,
            VariableKind.Choice,
            "",
            "How much the model reasons about each message. A higher level is slower and costs more, and not every model accepts every level.",
            // Execution modes such as ultra and persistent are not fixed efforts for one request.
            Choices: ["", "none", "minimal", "low", "medium", "high", "xhigh", "max"]
        ),
        new(
            OpenAiSmsModel,
            OpenAiGroup,
            VariableKind.Name,
            "",
            "Another OpenAI model for text messages. Empty means the same model as for email.",
            Pattern: "[A-Za-z0-9._:-]{1,128}"
        ),
        new(
            OpenAiSmsReasoning,
            OpenAiGroup,
            VariableKind.Choice,
            "",
            "How much the model reasons about each text message. Empty means the same level as for email, and default lets the model decide.",
            Choices: ["", ModelDecides, "none", "minimal", "low", "medium", "high", "xhigh", "max"]
        ),
        new(
            OpenAiRepliesDaily,
            OpenAiGroup,
            VariableKind.Count,
            "200",
            "The most replies that OpenAI reads for one user in a day, in all channels and accounts together (0 to 10,000).",
            0,
            10_000
        ),
        new(
            OpenAiSortingDaily,
            OpenAiGroup,
            VariableKind.Count,
            "1000",
            "The most messages that OpenAI sorts for one user in a day, in all channels and accounts together (0 to 10,000).",
            0,
            10_000
        ),
        new(
            OpenAiSmsSortingDaily,
            OpenAiGroup,
            VariableKind.Count,
            "200",
            "How many of them may be text messages (0 to 10,000).",
            0,
            10_000
        ),
        new(
            OpenAiSenderDaily,
            OpenAiGroup,
            VariableKind.Count,
            "20",
            "The most messages of one sender that OpenAI sorts for a user in a day (0 to 1,000).",
            0,
            1_000
        ),
        new(
            SmsMode,
            SmsGroup,
            VariableKind.Choice,
            "disabled",
            "What text messages do: disabled turns them off, simulation never contacts a provider, live sends real messages.",
            Choices: ["disabled", "simulation", "live"]
        ),
        new(
            SmsStop,
            SmsGroup,
            VariableKind.Flag,
            "0",
            "Stops every text message at once. Replies are still received, so that people can opt out."
        ),
        new(
            SmsLiveReminders,
            SmsGroup,
            VariableKind.Flag,
            "0",
            "In live mode, sends reminders to the phone of the person who asked for them."
        ),
        new(
            SmsLiveActions,
            SmsGroup,
            VariableKind.Flag,
            "0",
            "In live mode, a person may complete a task or snooze a reminder by replying."
        ),
        new(
            SmsLiveParticipants,
            SmsGroup,
            VariableKind.Flag,
            "0",
            "In live mode, sends invitations and messages to participants. Each one needs their written consent, unless the user takes the responsibility."
        ),
        new(
            SmsLiveReplies,
            SmsGroup,
            VariableKind.Flag,
            "0",
            "In live mode, sends a participant the answer that the owner texts back. When off, the answer waits as a draft."
        ),
        new(
            SmsLiveResponsibility,
            SmsGroup,
            VariableKind.Flag,
            "0",
            "In live mode, a user may take the responsibility for texting people who did not agree. The provider asks for consent and can block the number or the account."
        ),
        new(
            SmsVerifyService,
            SmsGroup,
            VariableKind.Name,
            "",
            "The Verify service that checks a person's phone, as VA and 32 characters. It is not the messaging service.",
            Pattern: "VA[0-9a-f]{32}"
        ),
        new(
            SmsCountries,
            SmsGroup,
            VariableKind.Name,
            "CA",
            "Countries whose numbers may receive messages. This version supports CA only. Empty allows none.",
            Pattern: "CA"
        ),
        new(
            SmsUseCases,
            SmsGroup,
            VariableKind.Name,
            "reminders,notifications,appointments,replies",
            "What the sender registration covers, separated by commas: reminders, notifications, appointments, replies.",
            Pattern: "(reminders|notifications|appointments|replies)(,(reminders|notifications|appointments|replies)){0,3}"
        ),
        new(
            SmsBudget,
            SmsGroup,
            VariableKind.Count,
            "1000",
            "The most that text messages may cost in a month, in cents of the currency. Opt-outs work even when it is spent.",
            1,
            10_000_000
        ),
        new(
            SmsCurrency,
            SmsGroup,
            VariableKind.Name,
            "USD",
            "The currency the provider bills in, as three letters.",
            Pattern: "[A-Z]{3}",
            Required: true
        ),
        new(
            SmsPriceOut,
            SmsGroup,
            VariableKind.Count,
            "8300",
            "The provider's price for one sent segment, in millionths of the currency. Copy it from your price list.",
            0,
            10_000_000
        ),
        new(
            SmsPriceCarrier,
            SmsGroup,
            VariableKind.Count,
            "8700",
            "The highest carrier fee for one sent segment, in millionths of the currency.",
            0,
            10_000_000
        ),
        new(
            SmsPriceIn,
            SmsGroup,
            VariableKind.Count,
            "8300",
            "The provider's price for one received segment, in millionths of the currency.",
            0,
            10_000_000
        ),
        new(
            SmsPriceNumber,
            SmsGroup,
            VariableKind.Count,
            "1150000",
            "The rent of one number for a month, in millionths of the currency.",
            0,
            1_000_000_000
        ),
        new(
            SmsPriceVerify,
            SmsGroup,
            VariableKind.Count,
            "58300",
            "The price of one phone verification with its text message, in millionths of the currency.",
            0,
            100_000_000
        ),
        new(
            SmsUserDaily,
            SmsGroup,
            VariableKind.Count,
            "30",
            "The most text messages that are sent for one user in a day (1 to 1,000).",
            1,
            1_000
        ),
        new(
            SmsRecipientDaily,
            SmsGroup,
            VariableKind.Count,
            "10",
            "The most text messages that one phone receives in a day (1 to 100).",
            1,
            100
        ),
        new(
            SmsVerifyDaily,
            SmsGroup,
            VariableKind.Count,
            "20",
            "The most phone verifications that the installation sends in a day (1 to 1,000).",
            1,
            1_000
        ),
        new(
            SmsValidMinutes,
            SmsGroup,
            VariableKind.Count,
            "240",
            "How long the provider may try to deliver a message, in minutes (5 to 600).",
            5,
            600
        ),
        new(
            SmsKeepDays,
            SmsGroup,
            VariableKind.Count,
            "180",
            "Days a conversation is kept after its last change, for text messages and email (30 to 1,095).",
            30,
            1_095
        ),
        new(
            SmsQuarantineDays,
            SmsGroup,
            VariableKind.Count,
            "90",
            "Days a number rests before an admin may give it to another user (30 to 3,650).",
            30,
            3_650
        ),
    ];

    public static VariableDefinition? Find(string? name) =>
        All.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal));
}
