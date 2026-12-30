using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsDraft;

// Opens a draft to read it again, for example one that an answer from the owner's phone left behind. Its message is made
// anew, because the item or the consent can have changed since.
internal sealed class GetSmsDraftQueryHandler(SmsStore store, SmsComposer composer, SmsDrafts drafts)
    : IRequestHandler<GetSmsDraftQuery, MessageDraftDto>
{
    public async Task<MessageDraftDto> Handle(GetSmsDraftQuery query, CancellationToken ct)
    {
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        var draft = await SmsDrafts.Find(db, query.Id, ct);
        return new(
            draft.Id,
            draft.ConversationId!.Value,
            key.OpenBody(draft.Id, draft.Body),
            draft.IncludeTitle,
            draft.Version,
            draft.UpdatedUtc,
            new(MessageChannels.Sms, composer.Preview(await drafts.Open(db, key, draft, ct)), null)
        );
    }
}
