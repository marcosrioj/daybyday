namespace DayByDay.Models.Messages.Constants;

// The words that a person accepts before DayByDay sends messages: what account holders choose for their own phone, the
// responsibility for texting people who did not agree, and what another person agrees to. A record keeps the version, so a
// change to any of them needs a new one here.
public static class SmsNotice
{
    public const string Version = "2026-12-29";
}
