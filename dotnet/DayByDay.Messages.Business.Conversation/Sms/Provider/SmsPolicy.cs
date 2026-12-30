using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Sms.Provider;

// The settings that an admin changes at run time, read each time they are needed. In simulation every feature is on,
// because nothing leaves the installation. In live mode each one has a switch of its own, which starts off.
internal sealed class SmsPolicy(IVariables variables)
{
    // The kinds of use that a sender registration covers.
    public const string Reminders = "reminders";
    public const string Notifications = "notifications";
    public const string Appointments = "appointments";
    public const string Replies = "replies";

    // The one answer to an opt-out, to a request for help or to a text of the user that did nothing. No switch, budget or
    // limit holds it back.
    public const string Control = "control";

    public string Mode => variables.Get(Variables.SmsMode);
    public bool Live => Mode == SmsModes.Live;
    public bool Simulated => Mode == SmsModes.Simulation;
    public bool Stopped => variables.Flag(Variables.SmsStop);

    // The provider whose numbers, phones and messages count in this mode, or null when text messages are off.
    public string? Provider =>
        Live ? LineEntry.Twilio
        : Simulated ? LineEntry.Simulated
        : null;

    public bool RemindersOn => On(Variables.SmsLiveReminders);
    public bool ActionsOn => On(Variables.SmsLiveActions);
    public bool ParticipantsOn => On(Variables.SmsLiveParticipants);
    public bool RepliesOn => On(Variables.SmsLiveReplies);

    // Whether a user may text a person who did not agree. It comes on top of the switches for messages with participants.
    public bool ResponsibilityOn => On(Variables.SmsLiveResponsibility);

    // A forwarded question belongs to the messages with participants.
    public bool Allows(string use) =>
        use switch
        {
            Reminders => RemindersOn,
            Notifications or Appointments => ParticipantsOn,
            Replies => RepliesOn,
            Control => Provider != null,
            _ => false,
        };

    public bool Covers(string use) =>
        use == Control || variables.Get(Variables.SmsUseCases).Split(',').Contains(use);

    public bool CoversCountry(string? country) =>
        country != null && variables.Get(Variables.SmsCountries).Split(',').Contains(country);

    public string? VerifyService =>
        variables.Get(Variables.SmsVerifyService) is { Length: > 0 } service ? service : null;

    public CostRules.Prices Prices =>
        new(
            variables.Get(Variables.SmsCurrency),
            variables.Count(Variables.SmsPriceOut),
            variables.Count(Variables.SmsPriceCarrier),
            variables.Count(Variables.SmsPriceIn),
            variables.Count(Variables.SmsPriceNumber),
            variables.Count(Variables.SmsPriceVerify)
        );

    // The limit is set in cents.
    public long BudgetMicros => variables.Count(Variables.SmsBudget) * 10_000L;
    public int UserDaily => variables.Count(Variables.SmsUserDaily);
    public int RecipientDaily => variables.Count(Variables.SmsRecipientDaily);
    public int VerifyDaily => variables.Count(Variables.SmsVerifyDaily);
    public TimeSpan Validity => TimeSpan.FromMinutes(variables.Count(Variables.SmsValidMinutes));
    public TimeSpan Keep => TimeSpan.FromDays(variables.Count(Variables.SmsKeepDays));
    public TimeSpan Quarantine => TimeSpan.FromDays(variables.Count(Variables.SmsQuarantineDays));

    private bool On(string live) => Simulated || (Live && variables.Flag(live));
}
