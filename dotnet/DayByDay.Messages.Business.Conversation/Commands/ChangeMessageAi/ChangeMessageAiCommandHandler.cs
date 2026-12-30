using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Settings;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.ChangeMessageAi;

// Saves what OpenAI may do in one scope. Only the user decides it, in the browser. A choice reaches an account that follows
// the wider scope, but OpenAI reads the messages of an account only after the user agreed to that for the account itself.
internal sealed class ChangeMessageAiCommandHandler(
    SmsStore store,
    Mailboxes mailboxes,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<ChangeMessageAiCommand, bool>
{
    public async Task<bool> Handle(ChangeMessageAiCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var choice = ChoiceRules.Of(request);
        Check(request);
        ChoiceRules.Check(choice);
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (request.AccountId is { } account)
        {
            await Account(db, request.Channel, account, ct);
        }
        var row = await db.Preferences.SingleOrDefaultAsync(
            row => row.Channel == request.Channel && row.AccountId == request.AccountId,
            ct
        );
        if ((row?.Version ?? 0) != request.Version)
        {
            throw ApiErrorException.Conflict;
        }
        if (row == null)
        {
            row = new()
            {
                Id = Guid.CreateVersion7(),
                UserId = db.UserScope,
                Channel = request.Channel,
                AccountId = request.AccountId,
                CreatedUtc = now,
            };
            db.Preferences.Add(row);
        }
        var before = Describe(row);
        Agree(row, request, choice, now);
        ChoiceRules.Set(row, choice, now);
        await db.SaveChangesAsync(ct);
        if (request.Channel != MessageChannels.Sms)
        {
            // Sorting reads new mail, and without it nothing of a mailbox is read that is not saved here.
            await db
                .Mailboxes.Where(row => request.AccountId == null || row.Id == request.AccountId)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, now), ct);
        }
        await transaction.CommitAsync(ct);
        var after = Describe(row);
        await history.Record(
            "messages_ai_update",
            MessageHistory.Target,
            [
                new FieldChange("Applies to", null, Scope(request)),
                .. before
                    .Keys.Where(field => before[field] != after[field])
                    .Select(field => new FieldChange(field, before[field], after[field])),
            ]
        );
        return true;
    }

    // An earlier agreement covers what the account did then. Anything that is turned on now, or that follows a wider scope
    // from now on, needs an agreement to the present words.
    private static void Agree(
        PreferenceEntry row,
        MessageAiRequestDto request,
        MessageChoiceDto choice,
        DateTimeOffset now
    )
    {
        if (!request.Allowed)
        {
            row.AllowedUtc = null;
            row.AllowedNotice = null;
            return;
        }
        var present = row.AllowedUtc != null && row.AllowedNotice == MessageNotices.Reading;
        if (present || (row.AllowedUtc != null && !ChoiceRules.Widens(row, choice)))
        {
            return;
        }
        if (request.NoticeVersion != MessageNotices.Reading)
        {
            throw new ApiErrorException("message_notice_changed", 409);
        }
        row.AllowedUtc = now;
        row.AllowedNotice = MessageNotices.Reading;
    }

    // The account that the choice is for has to work now. The first choice for a mailbox can come before any of its mail.
    private async Task Account(MessagesDbContext db, string channel, Guid account, CancellationToken ct)
    {
        if (channel == MessageChannels.Email)
        {
            await mailboxes.Row(db, mailboxes.Choose(account), ct);
        }
        else if ((await store.Phone(db, ct))?.Id != account)
        {
            throw new ApiErrorException("message_account_missing", 404);
        }
    }

    private static void Check(MessageAiRequestDto request)
    {
        if (request is { Channel: "", AccountId: not null })
        {
            throw ChoiceRules.Rejected("accountId", "An account belongs to a channel.");
        }
        if (request is { AccountId: null, Allowed: true })
        {
            throw ChoiceRules.Rejected("allowed", "Allow each account by itself.");
        }
    }

    private static string Scope(MessageAiRequestDto request) =>
        (request.Channel, request.AccountId) switch
        {
            ("", _) => "All messages",
            (MessageChannels.Sms, null) => "Text messages",
            (MessageChannels.Sms, _) => "This phone",
            (_, null) => "Email",
            _ => "This mailbox",
        };

    private static Dictionary<string, string?> Describe(PreferenceEntry row) =>
        new()
        {
            ["OpenAI may read the messages"] = row.AllowedUtc == null ? "No" : "Yes",
            ["Paused"] = row.PausedUtc == null ? "No" : "Yes",
            ["Understand replies"] = Said(row.Replies),
            ["Find the conversation"] = Said(row.Matching),
            ["Recognize confirmations"] = Said(row.Confirmations),
            ["Act on your reminders"] = Said(row.Actions),
            ["Pass on your answers"] = Said(row.Relay),
            ["Sort messages"] = Said(row.Sorting),
            ["Add tasks and events"] = row.Creation switch
            {
                PreferenceEntry.Automatic => "By itself",
                PreferenceEntry.Review => "After your review",
                PreferenceEntry.Off => "Off",
                _ => "As in the wider setting",
            },
            ["Link tasks and events"] = Said(row.Linking),
            ["Suggest changes"] = Said(row.Suggestions),
            ["Notifications"] = Said(row.Notices),
            ["Time zone"] = row.Zone ?? "As in the wider setting",
        };

    private static string Said(bool? value) =>
        value switch
        {
            true => "On",
            false => "Off",
            null => "As in the wider setting",
        };
}
