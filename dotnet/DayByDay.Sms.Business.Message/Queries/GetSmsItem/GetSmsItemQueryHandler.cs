using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Projections;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsItem;

internal sealed class GetSmsItemQueryHandler(SmsStore store, SmsPolicy policy, SmsItems items, SmsViews views)
    : IRequestHandler<GetSmsItemQuery, SmsItemDto>
{
    private const int MaxThreads = 20;

    public async Task<SmsItemDto> Handle(GetSmsItemQuery query, CancellationToken ct)
    {
        var item = await items.Get(query.ItemKind, query.ItemId, ct);
        await using var db = await store.Open(ct);
        var key = await store.FindKey(ct);
        var phone = await store.Phone(db, ct);
        var threads = await db
            .Conversations.AsNoTracking()
            .Where(row => row.ItemKind == item.Kind && row.ItemId == item.Id)
            .OrderByDescending(row => row.UpdatedUtc)
            .Take(MaxThreads)
            .ToArrayAsync(ct);
        return new(
            item.Kind,
            item.Id,
            item.Title,
            item.StartUtc,
            item.Date,
            await Problem(db, key, item, phone, ct),
            await Reminder(db, item, phone, ct),
            key == null ? [] : await views.Threads(db, key, threads, ct)
        );
    }

    // Why the user cannot turn on a reminder for it now, or null.
    private async Task<string?> Problem(
        SmsDbContext db,
        UserKey? key,
        SmsItem item,
        PhoneEntry? phone,
        CancellationToken ct
    )
    {
        if (policy.Provider == null || key == null)
        {
            return policy.Provider == null ? "disabled" : "no_key";
        }
        if (await store.Current(db, ct) is not { } route)
        {
            return "no_number";
        }
        return phone == null ? "no_phone"
            : await store.Suppressed(db, route.Line, phone.Digest, ct) ? "opted_out"
            : !phone.Reminders ? "reminders_off"
            : item.Series ? "choose_occurrence"
            : item.Completed ? "completed"
            : !ReminderRules.HasTime(item) ? "no_time"
            : null;
    }

    private static async Task<SmsReminderDto?> Reminder(
        SmsDbContext db,
        SmsItem item,
        PhoneEntry? phone,
        CancellationToken ct
    )
    {
        var row = await db
            .Reminders.AsNoTracking()
            .SingleOrDefaultAsync(
                row =>
                    row.ItemKind == item.Kind && row.ItemId == item.Id && row.State == ReminderEntry.Active,
                ct
            );
        if (row == null)
        {
            return null;
        }
        var state = await db
            .Messages.Where(message => message.Id == row.MessageId)
            .Select(message => message.State)
            .SingleOrDefaultAsync(ct);
        return new(
            row.Id,
            row.ItemKind,
            row.ItemId,
            item.Title,
            row.LeadMinutes ?? phone?.LeadMinutes ?? 0,
            row.LeadMinutes != null,
            row.DueUtc,
            row.SnoozedUtc,
            row.Reason,
            state
        );
    }
}
