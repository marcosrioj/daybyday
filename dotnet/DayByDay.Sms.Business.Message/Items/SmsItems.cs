using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Common.Persistence.Entities;

namespace DayByDay.Sms.Business.Message.Items;

// Reads tasks and events of the current user through the planner's own services, so a message never knows more than the
// person does.
internal sealed class SmsItems(ITasksService tasks, ICalendarService calendar, ILookupDigest digest)
{
    // The item with its canonical ID, or null when it does not exist any more.
    public async Task<SmsItem?> Find(string? kind, string? id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 256)
        {
            return null;
        }
        try
        {
            return kind switch
            {
                ConversationEntry.Task => Of(await tasks.Find(id, ct)),
                ConversationEntry.Event => Of(await calendar.Get(id, ct)),
                _ => null,
            };
        }
        catch (ApiErrorException error) when (error.Status == 404)
        {
            return null;
        }
    }

    public async Task<SmsItem> Get(string? kind, string? id, CancellationToken ct) =>
        await Find(kind, id, ct) ?? throw new ApiErrorException("sms_item_missing", 404);

    // A digest of what a message says about the item. It says nothing by itself and stays the same after a new key.
    public string Facts(SmsItem item) => digest.Of(item.About, "sms.item");

    private static SmsItem Of(TaskDto task) =>
        new(
            ConversationEntry.Task,
            task.Id,
            task.Title,
            null,
            null,
            task.DueDate,
            [.. (task.Reminders ?? []).Select(reminder => reminder.AtUtc)],
            task.Etag,
            task.Recurrence != null,
            false,
            task.ReadOnly,
            task.Completed,
            task.ItemsTotal > task.ItemsChecked,
            task.ListId
        );

    private static SmsItem Of(CalendarEventDto item) =>
        new(
            ConversationEntry.Event,
            item.Id,
            item.Title,
            item.StartUtc,
            item.EndUtc,
            item.DueDate,
            [],
            item.Etag,
            item.Recurring,
            item.Recurring && item.Id == item.SeriesId,
            item.ReadOnly,
            item.Completed,
            false,
            null
        );
}
