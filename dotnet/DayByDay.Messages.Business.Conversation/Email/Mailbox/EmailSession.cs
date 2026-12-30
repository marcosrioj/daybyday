using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// The mailbox a request works with, and the token to use it. CanManage says that the user also allowed managing mail.
internal sealed record EmailSession(
    Guid Id,
    IEmailProvider Provider,
    string Email,
    string Token,
    bool CanManage = false
)
{
    // The part of the provider that something needs, or the error that says that it has none.
    public T Use<T>()
        where T : class, IEmailProvider => Provider as T ?? throw ConnectedMailbox.Unsupported(Provider);
}
