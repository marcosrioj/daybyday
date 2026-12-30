namespace DayByDay.Messages.Business.Conversation.Controllers;

// What a person searches for travels in a header, so that a name or a word of a message stays out of request addresses and
// logs. A header carries plain ASCII, so the page escapes it as in an address.
internal static class SearchHeader
{
    public const string Name = "DayByDay-Search";

    public static string? Read(string? value) => value == null ? null : Uri.UnescapeDataString(value);
}
