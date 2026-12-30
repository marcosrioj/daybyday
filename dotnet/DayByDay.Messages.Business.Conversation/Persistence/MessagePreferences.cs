using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// Reads what the user allows OpenAI to do with the messages of one account. It is read again before each request and before
// each thing that a message does, because the user can change it while a message waits.
internal sealed class MessagePreferences(IOpenAiService openai, SmsPolicy policy)
{
    // What counts for the messages of this phone now. The phone is null once the user took it away.
    public async Task<PreferenceRules.Effective> For(
        MessagesDbContext db,
        PhoneEntry? phone,
        CancellationToken ct
    ) =>
        phone == null
            ? PreferenceRules.Effective.None
            : PreferenceRules.Resolve(
                await Scopes(db, MessageChannels.Sms, phone.Id, ct),
                await Facts(phone, ct)
            );

    public async Task<PreferenceRules.Effective> For(
        MessagesDbContext db,
        MailboxEntry mailbox,
        CancellationToken ct
    ) =>
        PreferenceRules.Resolve(
            await Scopes(db, MessageChannels.Email, mailbox.Id, ct),
            await Facts(mailbox, ct)
        );

    public async Task<PreferenceRules.Facts> Facts(PhoneEntry phone, CancellationToken ct) =>
        new(
            MessageChannels.Sms,
            (await openai.Status(ct)).Sms.Problem,
            phone.Commands,
            policy.ActionsOn,
            Connected: phone.RevokedUtc == null
        );

    public async Task<PreferenceRules.Facts> Facts(MailboxEntry mailbox, CancellationToken ct) =>
        new(
            MessageChannels.Email,
            (await openai.Status(ct)).Email.Problem,
            Kept: mailbox.KeptUtc != null,
            Connected: mailbox.DisconnectedUtc == null
        );

    // A mailbox of which nothing is saved yet.
    public async Task<PreferenceRules.Facts> Facts(CancellationToken ct) =>
        new(MessageChannels.Email, (await openai.Status(ct)).Email.Problem, Kept: false);

    public static async Task<PreferenceRules.Scopes> Scopes(
        MessagesDbContext db,
        string channel,
        Guid account,
        CancellationToken ct
    )
    {
        var rows = await db
            .Preferences.AsNoTracking()
            .Where(row =>
                (row.AccountId == null && (row.Channel == "" || row.Channel == channel))
                || (row.AccountId == account && row.Channel == channel)
            )
            .ToArrayAsync(ct);
        return Pick(rows, channel, account);
    }

    public static PreferenceRules.Scopes Pick(
        IReadOnlyCollection<PreferenceEntry> rows,
        string channel,
        Guid account
    ) =>
        new(
            rows.SingleOrDefault(row => row.Channel == ""),
            rows.SingleOrDefault(row => row.Channel == channel && row.AccountId == null),
            rows.SingleOrDefault(row => row.Channel == channel && row.AccountId == account)
        );
}
