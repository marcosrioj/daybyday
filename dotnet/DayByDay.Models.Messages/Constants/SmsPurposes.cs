namespace DayByDay.Models.Messages.Constants;

// What a consent covers. Each one is given on its own, and none includes another.
public static class SmsPurposes
{
    // The one-time code that proves that a person holds the phone.
    public const string Verification = "verification";

    // The account holder on their own phone.
    public const string Reminders = "reminders";
    public const string Commands = "commands";
    public const string Forwarding = "forwarding";
    public const string Previews = "previews";

    // The account holder answers for texting people who did not agree. It is no consent of those people.
    public const string Responsibility = "responsibility";

    // A participant, about the appointments they share with the account holder.
    public const string Appointments = "appointments";

    public static bool IsValid(string? purpose) =>
        purpose
            is Verification
                or Reminders
                or Commands
                or Forwarding
                or Previews
                or Responsibility
                or Appointments;
}
