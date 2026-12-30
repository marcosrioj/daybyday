namespace DayByDay.Models.Messages.Constants;

// What OpenAI can do with a message when the user allows it, in the order a page shows it. The first five are about a reply,
// and the others about the planner. Each one is a choice of its own.
public static class MessageOperations
{
    // Reads a reply that somebody wrote in their own words.
    public const string Replies = "replies";

    // Chooses between several conversations or reminders that a reply can be about.
    public const string Matching = "matching";

    // Recognizes that a person confirms the present time of an appointment.
    public const string Confirmations = "confirmations";

    // Completes a simple task or snoozes a reminder that the user answers.
    public const string Actions = "actions";

    // Passes the user's own words on to the one person they are for.
    public const string Relay = "relay";

    // Decides whether a message matters to the planner.
    public const string Sorting = "sorting";

    // Adds a task or an event: off, after a review, or by itself.
    public const string Creation = "creation";

    // Links a conversation to the task or event that it is about.
    public const string Linking = "linking";

    // Proposes a change of a task or an event, which the user always decides about.
    public const string Suggestions = "suggestions";

    public static readonly string[] All =
    [
        Replies,
        Matching,
        Confirmations,
        Actions,
        Relay,
        Sorting,
        Creation,
        Linking,
        Suggestions,
    ];
}
