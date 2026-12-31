using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Rights;

// What the caller may do on each channel. The user may do everything with their own messages. An assistant may do what the
// user granted it for that channel. One tool serves all channels, so each step checks the channel of the very message that it
// is about.
internal sealed class MessageRights(ICurrentUser user)
{
    public const string Read = "read";
    public const string Write = "write";
    public const string Send = "send";

    public bool May(string channel, string right) => user.Allows(McpScopes.Messages(channel, right));

    public void Require(string channel, string right)
    {
        if (!May(channel, right))
        {
            throw ApiErrorException.MissingScope(McpScopes.Messages(channel, right));
        }
    }

    public void RequireReplay(string channel)
    {
        RequireScope(McpScopes.Reprocess);
        Channels(Read, channel);
        Require(channel, Write);
        Require(channel, Send);
        RequireScope(McpScopes.PlanningRead);
        RequireScope(McpScopes.PlanningWrite);
    }

    private void RequireScope(string scope)
    {
        if (!user.Allows(scope))
        {
            throw ApiErrorException.MissingScope(scope);
        }
    }

    // A text message can show the title of its task or event, which is a record of the planner.
    public void RequireTitle(bool shown)
    {
        if (shown && !user.Allows(McpScopes.PlanningRead))
        {
            throw ApiErrorException.MissingScope(McpScopes.PlanningRead);
        }
    }

    // Whether the caller has something to do on this channel at all.
    public bool Any(string channel) => May(channel, Read) || May(channel, Write) || May(channel, Send);

    // The channels on which the caller has this right. One that the caller names has to be among them.
    public string[] Channels(string right, string? named = null)
    {
        if (named != null)
        {
            if (!MessageChannels.All.Contains(named))
            {
                throw ApiErrorException.Rejected(
                    "invalid_message",
                    "channel",
                    $"Use {string.Join(" or ", MessageChannels.All)}."
                );
            }
            Require(named, right);
            return [named];
        }
        return [.. MessageChannels.All.Where(channel => May(channel, right))];
    }
}
