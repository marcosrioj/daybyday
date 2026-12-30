using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// A request names one thing on one channel. Nothing is guessed when it names two or none.
internal static class ChannelRules
{
    public static void One(object? email, object? sms) => One("email", email, "sms", sms);

    public static void One(string first, object? one, string second, object? other)
    {
        if (one == null == (other == null))
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                one == null ? first : second,
                $"Send exactly one of {first} and {second}."
            );
        }
    }

    // A draft and a message stay on their channel.
    public static void Same(string channel, object? email, object? sms)
    {
        if ((channel == MessageChannels.Sms ? sms : email) == null)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                channel,
                $"This one goes by {channel}, so send its fields in {channel}."
            );
        }
    }

    // Field is what the ID of DayByDay is called in the request, so that the answer says which value is wrong.
    public static void One(MessageRefDto name, string field)
    {
        var count =
            (name.Id == null ? 0 : 1) + (name.RemoteId == null ? 0 : 1) + (name.ThreadId == null ? 0 : 1);
        if (count != 1)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                field,
                "Name it by its ID in DayByDay or by its remote ID, and only by one of them."
            );
        }
        if (name.AccountId != null && name.RemoteId == null)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "accountId",
                "Leave it out. What DayByDay saved belongs to its own account."
            );
        }
    }

    // The channel or the service of an account has nothing like it, whatever the user allows.
    public static ApiErrorException Unsupported(string field, string reason) =>
        new("message_unsupported", 409)
        {
            Details = new Dictionary<string, object?> { ["field"] = field, ["reason"] = reason },
        };
}
