using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.FindEmail;

// Asks every mailbox of the user, for the views across all kinds of records. One that is disconnected or refuses the request
// says why, and the others still answer. Nothing of it is saved.
internal sealed class FindEmailQueryHandler(MessageRights rights, Mailboxes mailboxes)
    : IRequestHandler<FindEmailQuery, EmailFindDto[]>
{
    public async Task<EmailFindDto[]> Handle(FindEmailQuery query, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Read);
        var found = new List<EmailFindDto>();
        foreach (var mailbox in mailboxes.All().Where(mailbox => mailbox.Can<IEmailReader>()))
        {
            try
            {
                found.Add(await Ask(mailbox.Id, query.Request, ct));
            }
            catch (ApiErrorException error) when (Unavailable(error))
            {
                found.Add(new(mailbox.Id, error.Message, [], false));
            }
        }
        return [.. found];
    }

    private async Task<EmailFindDto> Ask(Guid id, EmailFindRequestDto request, CancellationToken ct)
    {
        var session = await mailboxes.Require(id, ct);
        var reader = session.Use<IEmailReader>();
        var text = reader.Query(
            new(request.Text, request.Unread, Inbox: request.Unread, Since: request.SinceUtc)
        );
        if (text.Length == 0)
        {
            return new(id, null, [], false);
        }
        var page = await reader.List(session.Token, text, [], spamTrash: false, null, request.Limit, ct);
        var messages = await reader.MetadataMany(session.Token, page.Ids, ct);
        return new(id, null, [.. messages.Select(EmailProjection.Summary)], page.Next != null);
    }

    // Anything else is a failure of DayByDay itself.
    private static bool Unavailable(ApiErrorException error) =>
        error.Message.StartsWith("email_", StringComparison.Ordinal)
        || error.Message is "provider_reconnect" or "provider_disconnected";
}
