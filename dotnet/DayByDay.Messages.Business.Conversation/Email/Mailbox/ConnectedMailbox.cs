using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;

namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// A mailbox that the user has connected now. Its ID stays the same when they connect it again.
internal sealed record ConnectedMailbox(Guid Id, IEmailProvider Provider, EmailAccount Account)
{
    public bool Can<T>()
        where T : class, IEmailProvider => Provider is T;

    public void Need<T>()
        where T : class, IEmailProvider
    {
        if (!Can<T>())
        {
            throw Unsupported(Provider);
        }
    }

    public static ApiErrorException Unsupported(IEmailProvider provider) =>
        ChannelRules.Unsupported(
            "accountId",
            $"The mail service {provider.Id} cannot do this. Use another account or do it in the mailbox."
        );
}
