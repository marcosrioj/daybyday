namespace DayByDay.Models.Messages.Constants;

// The steps of a message whose outcome is kept with it. Each one has one outcome at most.
public static class MessageStages
{
    // It was saved, or a rule left it out.
    public const string Intake = "intake";

    // What it did as an answer.
    public const string Reply = "reply";

    // What it means for the planner.
    public const string Sorting = "sorting";

    // What the user decided about it.
    public const string Review = "review";
}
