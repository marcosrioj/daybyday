using System.Globalization;
using DayByDay.Sms.Business.Message.Items;

namespace DayByDay.Sms.Business.Message.BusinessRules;

// The words of every message. They stay inside the GSM alphabet, in French without the accents that it lacks, so that a
// message costs as few segments as possible. A title, a name or a question is put in only where the person who shares it
// chose that, and a message never carries a link.
internal static class WordingRules
{
    public const string English = "en";
    public const string French = "fr";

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
        SmsItem item,
        TimeZoneInfo zone,
        string code,
        bool title,
        bool done,
        bool commands,
        bool introduce
    )
    {
        var when = When(item, zone, English);
        var what = title
            ? $"{Short(item.Title, MaxTitle)}{(when == "" ? "" : $" - {when}")}"
            : (item.IsTask ? "a task" : "an event")
                + (when == "" ? "" : $" {(item.IsTask ? "for" : "on")} {when}");
        var actions =
            !commands ? ""
            : done ? $" Text back DONE {code}, or SNOOZE {code} 30."
            : $" Text back SNOOZE {code} 30.";
        return Final($"DayByDay reminder: {what}.{actions}{(introduce ? OptOut(English) : "")}");
    }

    // A participant's question or confirmation, on another message and another leg than theirs. Code is null when the
    // person did not allow replies that do something.
    public static string Notification(
        SmsItem item,
        TimeZoneInfo zone,
        string participant,
        string? question,
        bool isQuestion,
        bool preview,
        string? code,
        bool introduce
    )
    {
        var when = When(item, zone, English);
        var who = preview ? Short(participant, MaxTitle) : "a participant";
        var about = when == "" ? "" : $" {(isQuestion ? "about " : "")}{when}";
        var quote = preview && isQuestion ? $" \"{Short(question ?? "", MaxQuote)}\"" : "";
        var action =
            !isQuestion ? ""
            : code == null ? " Open DayByDay to answer."
            : $" Text back REPLY {code} and your answer, or open DayByDay.";
        return Final(
            $"DayByDay: {who} {(isQuestion ? "asked" : "confirmed")}{about}.{quote}{action}{(introduce ? OptOut(English) : "")}"
        );
    }

    // ---- a participant's phone ----

    // The first message about an item. It says who writes, about what, how to answer and how to stop.
    public static string Invitation(
        SmsItem item,
        TimeZoneInfo zone,
        string sender,
        string text,
        string code,
        bool title,
        string language
    )
    {
        var time = When(item, zone, language);
        var when = time == "" ? "" : $": {time}{(item.StartUtc == null ? "" : $" ({City(zone)})")}";
        if (language == French)
        {
            var nom = title ? $" \"{Short(item.Title, MaxTitle)}\"" : "";
            return Final(
                $"{sender} via DayByDay: votre rendez-vous{nom}{when}.{Note(text)}"
                    + $" R\u00e9pondez CONFIRMER {code}, ou QUESTION {code} et votre question.{OptOut(French)}"
            );
        }
        var name = title ? $" \"{Short(item.Title, MaxTitle)}\"" : "";
        return Final(
            $"{sender} via DayByDay: your appointment{name}{when}.{Note(text)}"
                + $" Reply CONFIRM {code}, or ASK {code} and your question.{OptOut(English)}"
        );
    }

    // A later message in the same conversation, such as an answer. The code is new in each one.
    public static string Message(
        string sender,
        string text,
        string code,
        bool confirmed,
        bool introduce,
        string language
    )
    {
        if (language == French)
        {
            var choix = confirmed ? $"QUESTION {code}" : $"CONFIRMER {code}, ou QUESTION {code}";
            return Final(
                $"{sender}:{Note(text)} R\u00e9pondez {choix} et votre question.{(introduce ? OptOut(French) : "")}"
            );
        }
        var choice = confirmed ? $"ASK {code}" : $"CONFIRM {code}, or ASK {code}";
        return Final(
            $"{sender}:{Note(text)} Reply {choice} and your question.{(introduce ? OptOut(English) : "")}"
        );
    }

    // ---- both ----

    // The one answer to an opt-out that the provider did not confirm itself.
    public static string Goodbye(string language) =>
        language == French
            ? "DayByDay: vous ne recevrez plus de messages. C'est confirm\u00e9."
            : "DayByDay: you are opted out and will receive no more messages.";

    public static string Help(string sender, string language) =>
        Final(
            language == French
                ? $"DayByDay envoie des rappels et des messages de rendez-vous pour {sender}. ARRET pour ne plus en recevoir."
                : $"DayByDay sends reminders and appointment messages for {sender}. Reply STOP to receive no more."
        );

    // The date and the time in a zone, or empty for an item without either.
    public static string When(SmsItem item, TimeZoneInfo zone, string language)
    {
        if (item.StartUtc is { } start)
        {
            var local = TimeZoneInfo.ConvertTime(start, zone);
            var day = Day(DateOnly.FromDateTime(local.DateTime), language);
            return language == French
                ? string.Create(CultureInfo.InvariantCulture, $"{day}, {local.Hour} h {local.Minute:00}")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"{day}, {(local.Hour + 11) % 12 + 1}:{local.Minute:00} {(local.Hour < 12 ? "am" : "pm")}"
                );
        }
        return item.Date is { } date ? Day(date, language) : "";
    }

    private static string Day(DateOnly date, string language) =>
        language == French
            ? $"{Jours[(int)date.DayOfWeek]} {date.Day} {Mois[date.Month - 1]}"
            : $"{Days[(int)date.DayOfWeek]}, {Months[date.Month - 1]} {date.Day}";

    // America/Toronto reads as Toronto, so that a person elsewhere knows which clock is meant.
    private static string City(TimeZoneInfo zone) =>
        zone.Id[(zone.Id.LastIndexOf('/') + 1)..].Replace('_', ' ');

    private static string OptOut(string language) =>
        language == French
            ? " ARRET pour ne plus recevoir de messages, AIDE pour de l'aide."
            : " Reply STOP to opt out, HELP for help.";

    private static string Note(string text) => text == "" ? "" : $" {text}{(Ends(text) ? "" : ".")}";

    private static bool Ends(string text) => text[^1] is '.' or '!' or '?' or ':';

    // One line, and cut at a word when it is too long. A character of two halves is never cut in the middle.
    private static string Short(string text, int max)
    {
        var line = string.Join(
            ' ',
            SegmentRules.Clean(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        );
        if (line.Length <= max)
        {
            return line;
        }
        var cut = line[..(char.IsHighSurrogate(line[max - 4]) ? max - 4 : max - 3)];
        var space = cut.LastIndexOf(' ');
        return (space > max / 2 ? cut[..space] : cut).TrimEnd() + "...";
    }

    private static string Final(string text) => SegmentRules.Clean(text);
}
