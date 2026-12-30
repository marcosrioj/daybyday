using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Models.Messages.Dtos.Conversation;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// What an account can do now for this caller. Everything that a channel knows is named, so a client shows only what works
// and can say why the rest does not. The server looks at the same things again when somebody asks for one of them.
internal static class CapabilityRules
{
    public const string Send = "send";
    public const string Reply = "reply";
    public const string Forward = "forward";
    public const string Drafts = "drafts";
    public const string Attachments = "attachments";
    public const string Search = "search";
    public const string Labels = "labels";
    public const string Organize = "organize";
    public const string Trash = "trash";
    public const string Capture = "capture";
    public const string Import = "import";
    public const string Reminders = "reminders";

    // Why something does not work, the first reason first.
    public const string Unsupported = "unsupported";
    public const string Disconnected = "disconnected";
    public const string Permission = "permission";
    public const string NotAllowed = "not_allowed";
    public const string NotSetUp = "not_set_up";

    // Supported is what the service can do, Granted what the user allowed DayByDay to do there, Allowed what they allowed
    // this caller, and Ready whether everything else that it needs is there.
    public sealed record Need(
        string Name,
        bool Supported,
        bool Allowed,
        bool Granted = true,
        bool Ready = true
    );

    public static (string[] Can, MessageBlockedDto[] Blocked) Of(IEnumerable<Need> needs, bool connected)
    {
        var all = needs.Select(need => (need.Name, Reason: Reason(need, connected))).ToArray();
        return (
            [.. all.Where(item => item.Reason == null).Select(item => item.Name)],
            [
                .. all.Where(item => item.Reason != null)
                    .Select(item => new MessageBlockedDto(item.Name, item.Reason!)),
            ]
        );
    }

    private static string? Reason(Need need, bool connected) =>
        !need.Supported ? Unsupported
        : !connected ? Disconnected
        : !need.Granted ? Permission
        : !need.Allowed ? NotAllowed
        : !need.Ready ? NotSetUp
        : null;
}
