using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Settings;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessageAi;

// The choices for OpenAI in every scope, and what each one comes to now.
internal sealed class GetMessageAiQueryHandler(
    SmsStore store,
    Mailboxes mailboxes,
    MessagePreferences preferences,
    DailyLimits limits,
    IOpenAiService openai,
    TimeProvider clock
) : IRequestHandler<GetMessageAiQuery, MessageAiDto>
{
    public async Task<MessageAiDto> Handle(GetMessageAiQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var rows = await db.Preferences.AsNoTracking().ToArrayAsync(ct);
        var status = await openai.Status(ct);
        var scopes = new List<MessageAiScopeDto> { Wide(rows, "", status.Email) };
        scopes.AddRange(await Email(db, rows, status.Email, ct));
        scopes.AddRange(await Sms(db, rows, status.Sms, ct));
        return new(
            MessageNotices.Reading,
            [.. scopes],
            [
                .. (await limits.Used(db, store, clock.GetUtcNow(), ct)).Select(row => new MessageAiLimitDto(
                    row.Operation,
                    row.Channel,
                    row.Used,
                    row.Most
                )),
            ]
        );
    }

    // Every mailbox that is connected, also one of which nothing is saved yet.
    private async Task<List<MessageAiScopeDto>> Email(
        MessagesDbContext db,
        PreferenceEntry[] rows,
        OpenAiModelDto model,
        CancellationToken ct
    )
    {
        var connected = mailboxes.All();
        var known = await db.Mailboxes.AsNoTracking().ToDictionaryAsync(row => row.Id, ct);
        var scopes = new List<MessageAiScopeDto>();
        if (connected.Length > 0)
        {
            scopes.Add(Wide(rows, MessageChannels.Email, model));
        }
        foreach (var mailbox in connected)
        {
            scopes.Add(
                Of(
                    MessagePreferences.Pick(rows, MessageChannels.Email, mailbox.Id),
                    known.TryGetValue(mailbox.Id, out var row)
                        ? await preferences.Facts(row, ct)
                        : await preferences.Facts(ct),
                    mailbox.Id,
                    mailbox.Provider.Id,
                    mailbox.Account.Email,
                    model
                )
            );
        }
        return scopes;
    }

    private async Task<List<MessageAiScopeDto>> Sms(
        MessagesDbContext db,
        PreferenceEntry[] rows,
        OpenAiModelDto model,
        CancellationToken ct
    )
    {
        if (await store.Phone(db, ct) is not { } phone || await store.FindKey(ct) is not { } key)
        {
            return [];
        }
        return
        [
            Wide(rows, MessageChannels.Sms, model),
            Of(
                MessagePreferences.Pick(rows, MessageChannels.Sms, phone.Id),
                await preferences.Facts(phone, ct),
                phone.Id,
                phone.Provider,
                PhoneRules.Mask(key.OpenPhone(phone.Id, phone.Number)),
                model
            ),
        ];
    }

    // A scope without an account of its own: what the accounts in it follow.
    private static MessageAiScopeDto Wide(PreferenceEntry[] rows, string channel, OpenAiModelDto model)
    {
        var personal = rows.SingleOrDefault(row => row.Channel == "");
        return Of(
            new(
                personal,
                channel == ""
                    ? null
                    : rows.SingleOrDefault(row => row.Channel == channel && row.AccountId == null)
            ),
            new(channel, model.Problem),
            null,
            null,
            null,
            model
        );
    }

    private static MessageAiScopeDto Of(
        PreferenceRules.Scopes scopes,
        PreferenceRules.Facts facts,
        Guid? account,
        string? provider,
        string? label,
        OpenAiModelDto model
    )
    {
        var own =
            account != null ? scopes.Account
            : facts.Channel != "" ? scopes.Channel
            : scopes.Personal;
        var notices = PreferenceRules.Notices(scopes);
        var list = PreferenceRules.List(scopes);
        var zone = PreferenceRules.Zone(scopes);
        return new(
            facts.Channel,
            account,
            provider,
            label,
            own?.PausedUtc != null,
            own?.AllowedUtc,
            own?.AllowedNotice == MessageNotices.Former,
            model.Model,
            model.Effort,
            model.Problem,
            [
                .. MessageOperations.All.Select(operation =>
                {
                    var choice = PreferenceRules.Choose(scopes, operation);
                    var (state, reason) =
                        account == null
                            ? PreferenceRules.Wide(scopes, operation, facts)
                            : PreferenceRules.State(scopes, operation, facts);
                    return new MessageAiOperationDto(
                        operation,
                        PreferenceRules.Own(own, operation),
                        choice.Value,
                        choice.Origin,
                        state,
                        reason
                    );
                }),
            ],
            new(own?.TaskListId, list.Value, list.Origin),
            facts.Channel == MessageChannels.Sms ? null : new(own?.Zone, zone.Value, zone.Origin),
            new(own?.Notices is { } chosen ? Switch(chosen) : null, Switch(notices.Value), notices.Origin),
            own?.Version ?? 0
        );
    }

    private static string Switch(bool value) => value ? PreferenceRules.On : PreferenceRules.Off;
}
