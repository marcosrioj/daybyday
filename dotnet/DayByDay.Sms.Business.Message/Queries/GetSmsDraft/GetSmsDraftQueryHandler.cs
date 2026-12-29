using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Common.Persistence.Encryption;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsDraft;

// Opens a draft to read it again, for example one that an answer from the owner's phone left behind. Its message is made
// anew, because the item or the consent can have changed since.
internal sealed class GetSmsDraftQueryHandler(SmsStore store, SmsComposer composer, SmsDrafts drafts)
    : IRequestHandler<GetSmsDraftQuery, SmsDraftDto>
{
    public async Task<SmsDraftDto> Handle(GetSmsDraftQuery query, CancellationToken ct)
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
            composer.Preview(await drafts.Open(db, key, draft, ct))
        );
    }
}
