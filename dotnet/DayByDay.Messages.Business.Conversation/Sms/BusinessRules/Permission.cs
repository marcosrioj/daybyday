namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// What allows messages to a phone for one purpose from one number, or why nothing does.
internal enum Permission
{
    // Nobody agreed to anything.
    Missing,

    // The person said no, and nothing of their own came after it.
    Declined,

    // The person did not agree. The user answers for texting them.
    Responsibility,

    // The person did not agree but wrote first, and this answers them in the same conversation.
    Asked,

    // The person agreed.
    Consent,
}
