using System.Globalization;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// The words of every message. They stay inside the GSM alphabet, in French without the accents that it lacks, so that a
// message costs as few segments as possible. A title, a name or a question is put in only where the person who shares it
// chose that, and a message never carries a link.
internal static class WordingRules
{
    public const string English = "en";
    public const string French = "fr";

    // What the owner's own phone gets after an opt-out that the provider did not confirm itself, and after HELP.
    public const string OwnerGoodbye = "DayByDay: you are opted out and will receive no more messages.";
    public const string OwnerHelp =
        "DayByDay sends you reminders and the answers of people you text. Reply STOP to receive no more.";

    // A title or a question is shortened in a message. The whole text is in DayByDay.
    private const int MaxTitle = 60;
    private const int MaxQuote = 160;

    private static readonly string[] Months =
    [
        "Jan",
        "Feb",
        "Mar",
        "Apr",
        "May",
        "Jun",
        "Jul",
        "Aug",
        "Sep",
        "Oct",
        "Nov",
        "Dec",
    ];

    private static readonly string[] Mois =
    [
        "janv.",
        "f\u00e9vr.",
        "mars",
        "avril",
        "mai",
        "juin",
        "juill.",
        "aout",
        "sept.",
        "oct.",
        "nov.",
        "d\u00e9c.",
    ];

    private static readonly string[] Days = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly string[] Jours = ["dim.", "lun.", "mar.", "mer.", "jeu.", "ven.", "sam."];

    // ---- the owner's phone ----

    // Done is offered for a simple task only. Commands says whether the person allowed replies that do something.
    public static string Reminder(
        PlannerItem item,
        TimeZoneInfo zone,
        bool title,
        bool done,
        bool commands,
        bool introduce
    )
    {
        var actions =
            !commands ? ""
            : done ? " Reply DONE, or SNOOZE 30."
            : " Reply SNOOZE 30.";
        return Final(
            $"DayByDay reminder: {What(item, zone, title)}.{actions}{(introduce ? OptOut(English) : "")}"
        );
    }

    // The same by email, which has room for all of it.
    public static string ReminderEmail(PlannerItem item, TimeZoneInfo zone, bool done)
    {
        var when = When(item, zone, English);
        return string.Join(
            '\n',
            new[]
            {
                item.Title.Trim(),
                when == "" || item.StartUtc == null ? when : $"{when} ({City(zone)})",
                item.Location.Trim(),
                "",
                done
                    ? "Reply DONE to complete the task, or SNOOZE 30 to get this reminder again in 30 minutes."
                    : "Reply SNOOZE 30 to get this reminder again in 30 minutes.",
                "",
                "You asked DayByDay for this reminder. It went from your mailbox to yourself.",
            }.Where((line, index) => index > 2 || line != "")
        );
    }

    // What a participant wrote, on another message and another leg than theirs. When is the time that the conversation was
    // about. Answers says whether the person allowed replies that do something.
    public static string Notification(
        string when,
        string participant,
        string text,
        bool confirmed,
        bool preview,
        bool answers,
        bool introduce
    )
    {
        var who = preview ? Short(participant, MaxTitle) : "a participant";
        var about = when == "" ? "" : $" {(confirmed ? "" : "about ")}{when}";
        var quote = preview && !confirmed && text != "" ? $": \"{Short(text, MaxQuote)}\"" : ".";
        var action =
            confirmed ? ""
            : answers ? " Reply with your answer, or open DayByDay."
            : " Open DayByDay to answer.";
        return Final(
            $"DayByDay: {who} {(confirmed ? "confirmed" : "wrote")}{about}{quote}{action}{(introduce ? OptOut(English) : "")}"
        );
    }

    // The answers to the owner's own text. Without one the text did what it said.

    // Nothing happened, for whatever reason. DayByDay shows it next to the text.
    public static string Nothing(bool introduce) =>
        "DayByDay: your text changed nothing and went to nobody. Open DayByDay to see why."
        + (introduce ? OptOut(English) : "");

    // These say what became of a text that answered nothing. Changing something that exists waits for the user in DayByDay.
    public static string Added(PlannerItem item, TimeZoneInfo zone, bool title, bool introduce) =>
        Final($"DayByDay: added: {What(item, zone, title)}.{(introduce ? OptOut(English) : "")}");

    public static string Linked(PlannerItem item, TimeZoneInfo zone, bool title, bool introduce) =>
        Final(
            $"DayByDay: your text is now with: {What(item, zone, title)}.{(introduce ? OptOut(English) : "")}"
        );

    public static string Suggested(PlannerItem item, TimeZoneInfo zone, bool title, bool introduce) =>
        Final(
            $"DayByDay: open DayByDay to confirm the change: {What(item, zone, title)}.{(introduce ? OptOut(English) : "")}"
        );

    // These name the one of several things that the text was about.
    public static string Completed(PlannerItem item, TimeZoneInfo zone, bool title) =>
        Final($"DayByDay: complete: {What(item, zone, title)}.");

    public static string Snoozed(PlannerItem item, TimeZoneInfo zone, bool title, DateTimeOffset due) =>
        Final(
            $"DayByDay: you get this reminder again {When(due, null, zone, English)}: {What(item, zone, title)}."
        );

    public static string Passed(string when, string participant, bool preview) =>
        Final(
            $"DayByDay: your answer goes to {(preview ? Short(participant, MaxTitle) : "a participant")}{(when == "" ? "" : $" about {when}")}."
        );

    private static string What(PlannerItem item, TimeZoneInfo zone, bool title)
    {
        var when = When(item, zone, English);
        return title
            ? $"{Short(item.Title, MaxTitle)}{(when == "" ? "" : $" - {when}")}"
            : (item.IsTask ? "a task" : "an event")
                + (when == "" ? "" : $" {(item.IsTask ? "for" : "on")} {when}");
    }

    // Somebody without a name is their last digits. A masked number would need characters outside the alphabet.
    public static string Person(string name, string number) =>
        name.Length > 0 ? name
        : PhoneRules.IsPhone(number) ? $"the number ending in {number[^4..]}"
        : $"the number {number}";

    // ---- a participant's phone ----

    // These messages are the user's own. Each one names the user and never the product, which the person does not know.

    // The first message about an item, to a person who agreed. It says who writes, about what and how to confirm. The first
    // message to a phone also says how to stop.
    public static string Invitation(
        PlannerItem item,
        TimeZoneInfo zone,
        string sender,
        string text,
        bool title,
        bool introduce,
        string language
    )
    {
        var time = When(item, zone, language);
        var when = time == "" ? "" : $": {time}{(item.StartUtc == null ? "" : $" ({City(zone)})")}";
        var name = title ? $" \"{Short(item.Title, MaxTitle)}\"" : "";
        return Final(
            (
                language == French
                    ? $"{sender}: votre rendez-vous{name}{when}.{Note(text)} R\u00e9pondez CONFIRMER, ou \u00e9crivez votre question."
                    : $"{sender}: your appointment{name}{when}.{Note(text)} Reply CONFIRM, or write your question."
            ) + (introduce ? OptOut(language) : "")
        );
    }

    // Every other message is the user's own words after their name, and nothing else once the phone knows how to stop. Title
    // is null when the user keeps it, and in a message that is not the first one of its conversation.
    public static string Message(string sender, string text, string? title, bool introduce, string language)
    {
        var about =
            title == null ? ""
            : language == French ? $" au sujet de \"{Short(title, MaxTitle)}\""
            : $" about \"{Short(title, MaxTitle)}\"";
        return Final($"{sender}{about}:{(introduce ? Note(text) + OptOut(language) : $" {text}")}");
    }

    // The one answer to an opt-out that the provider did not confirm itself. Sender is empty after the user took their name
    // or their phone away.
    public static string Goodbye(string sender, string language)
    {
        var from = sender == "" ? "" : sender + ": ";
        return Final(
            language == French
                ? $"{from}Vous ne recevrez plus de messages. C'est confirm\u00e9."
                : $"{from}You are opted out and will receive no more messages."
        );
    }

    public static string Help(string sender, string language) =>
        Final(
            language == French
                ? $"Ce num\u00e9ro envoie des messages {(sender == "" ? "personnels" : $"de {sender}")}. ARRET pour ne plus en recevoir."
                : $"This number sends {(sender == "" ? "personal messages" : $"messages from {sender}")}. Reply STOP to receive no more."
        );

    public static string When(PlannerItem item, TimeZoneInfo zone, string language) =>
        When(item.StartUtc, item.Date, zone, language);

    // The date and the time in a zone, or empty without either.
    public static string When(DateTimeOffset? start, DateOnly? date, TimeZoneInfo zone, string language)
    {
        if (start is not { } instant)
        {
            return date is { } whole ? Day(whole, language) : "";
        }
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        var day = Day(DateOnly.FromDateTime(local.DateTime), language);
        return language == French
            ? string.Create(CultureInfo.InvariantCulture, $"{day}, {local.Hour} h {local.Minute:00}")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{day}, {(local.Hour + 11) % 12 + 1}:{local.Minute:00} {(local.Hour < 12 ? "am" : "pm")}"
            );
    }

    private static string Day(DateOnly date, string language) =>
        language == French
            ? $"{Jours[(int)date.DayOfWeek]} {date.Day} {Mois[date.Month - 1]}"
            : $"{Days[(int)date.DayOfWeek]}, {Months[date.Month - 1]} {date.Day}";

    // America/Toronto reads as Toronto, so that a person elsewhere knows which clock is meant.
    private static string City(TimeZoneInfo zone) =>
        zone.Id[(zone.Id.LastIndexOf('/') + 1)..].Replace('_', ' ');

    private static string OptOut(string language) =>
        language == French ? " ARRET pour ne plus recevoir de messages." : " Reply STOP to opt out.";

    private static string Note(string text) => text == "" ? "" : $" {text}{(Ends(text) ? "" : ".")}";

    private static bool Ends(string text) => text[^1] is '.' or '!' or '?' or ':';

    // One line, and cut at a word when it is too long. A character of two halves is never cut in the middle.
    private static string Short(string text, int max)
    {
        var line = string.Join(
            ' ',
            TextRules.Clean(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        );
        if (line.Length <= max)
        {
            return line;
        }
        var cut = line[..(char.IsHighSurrogate(line[max - 4]) ? max - 4 : max - 3)];
        var space = cut.LastIndexOf(' ');
        return (space > max / 2 ? cut[..space] : cut).TrimEnd() + "...";
    }

    private static string Final(string text) => TextRules.Clean(text);
}
