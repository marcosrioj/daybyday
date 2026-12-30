namespace DayByDay.Models.Messages.Constants;

// What a step came to. The reason next to it says why, when that is not clear by itself.
public static class MessageResults
{
    // The step still has to happen, or OpenAI was asked and the answer is not known yet.
    public const string Waiting = "waiting";
    public const string Started = "started";

    public const string Saved = "saved";
    public const string Skipped = "skipped";
    public const string Failed = "failed";

    // A reply: kept with its conversation, kept as a private note, left for the user to look at, or one of the things that
    // it can do.
    public const string Filed = "filed";
    public const string Noted = "noted";
    public const string Unclear = "unclear";
    public const string Completed = "completed";
    public const string Snoozed = "snoozed";
    public const string Passed = "passed";
    public const string Drafted = "drafted";
    public const string Confirmed = "confirmed";

    // Sorting: nothing to do, or what was found, made or offered.
    public const string Ignored = "ignored";
    public const string Created = "created";
    public const string Linked = "linked";
    public const string Offered = "offered";
    public const string Suggested = "suggested";

    // The decision of the user.
    public const string Applied = "applied";
    public const string Dismissed = "dismissed";
}
