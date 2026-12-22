using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Operations.Business.Backup.Archive;

internal static class ArchiveJson
{
    public static readonly JsonSerializerOptions File = new()
    {
        MaxDepth = 6,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new UtcInstantConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { SelectColumns } },
    };

    // Freeze the archive columns of the database rows. User IDs, navigation graphs and future entity properties stay
    // outside the file. The archive's own records are written as they are.
    private static void SelectColumns(JsonTypeInfo type)
    {
        string[]? columns = type.Type switch
        {
            var t when t == typeof(ActivityEntry) =>
            [
                "id",
                "interactionId",
                "source",
                "agent",
                "action",
                "status",
                "target",
                "detail",
                "outcome",
                "startedUtc",
                "finishedUtc",
                "changesJson",
            ],
            var t when t == typeof(QuestionEntry) =>
            [
                "id",
                "question",
                "answer",
                "version",
                "createdUtc",
                "updatedUtc",
                "source",
                "agent",
            ],
            var t when t == typeof(QuestionVersionEntry) =>
            [
                "id",
                "questionId",
                "recordVersion",
                "operation",
                "operationId",
                "source",
                "agent",
                "beforeJson",
                "afterJson",
                "createdUtc",
                "undoneUtc",
            ],
            var t when t == typeof(TaskListEntry) =>
            [
                "id",
                "title",
                "position",
                "version",
                "createdUtc",
                "updatedUtc",
                "deletedUtc",
                "provider",
                "externalId",
                "externalEtag",
                "syncState",
                "lastSyncedUtc",
            ],
            var t when t == typeof(CalendarEntry) =>
            [
                "id",
                "title",
                "zone",
                "primary",
                "version",
                "createdUtc",
                "updatedUtc",
                "deletedUtc",
                "provider",
                "externalId",
                "externalEtag",
                "syncState",
                "lastSyncedUtc",
            ],
            var t when t == typeof(TaskEntry) =>
            [
                "id",
                "listId",
                "parentId",
                "title",
                "description",
                "dueDate",
                "deadline",
                "completed",
                "completedUtc",
                "position",
                "priority",
                "estimateMinutes",
                "remindersJson",
                "recurrenceRule",
                "readOnly",
                "linksJson",
                "webLink",
                "source",
                "version",
                "createdUtc",
                "updatedUtc",
                "deletedUtc",
                "provider",
                "externalId",
                "externalEtag",
                "syncState",
                "lastSyncedUtc",
                "pushTruncated",
            ],
            var t when t == typeof(TaskItemEntry) =>
            [
                "id",
                "taskId",
                "naturalKey",
                "text",
                "checked",
                "checkedUtc",
                "position",
                "version",
                "createdUtc",
                "updatedUtc",
            ],
            var t when t == typeof(EventEntry) =>
            [
                "id",
                "calendarId",
                "title",
                "description",
                "location",
                "startUtc",
                "endUtc",
                "startDate",
                "endDate",
                "zone",
                "recurrenceRule",
                "seriesId",
                "originalStartUtc",
                "originalStartDate",
                "cancelled",
                "visibility",
                "transparency",
                "colorId",
                "reminderMode",
                "remindersJson",
                "attendeesJson",
                "meetingLink",
                "webLink",
                "completed",
                "readOnly",
                "source",
                "version",
                "createdUtc",
                "updatedUtc",
                "deletedUtc",
                "provider",
                "externalId",
                "externalEtag",
                "syncState",
                "lastSyncedUtc",
                "pushTruncated",
            ],
            var t when t == typeof(RecordVersionEntry) =>
            [
                "id",
                "kind",
                "recordId",
                "recordVersion",
                "operation",
                "operationId",
                "source",
                "agent",
                "beforeJson",
                "afterJson",
                "createdUtc",
                "undoneUtc",
            ],
            var t when t == typeof(Tag) => ["id", "name"],
            var t when t == typeof(QuestionTag) => ["questionId", "tagId", "position"],
            _ => null,
        };
        if (columns == null)
        {
            return;
        }
        foreach (var property in type.Properties.ToArray())
        {
            int order = Array.IndexOf(columns, property.Name);
            if (order >= 0)
            {
                property.Order = order;
                // Files from before the assistant's name was kept do not have it. A row without one leaves it out, so
                // the checksum of such a file still matches.
                property.IsRequired = property.Name != "agent";
                if (!property.IsRequired)
                {
                    property.ShouldSerialize = (_, value) => value != null;
                }
            }
            else
            {
                type.Properties.Remove(property);
            }
        }
    }

    private sealed class UtcInstantConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(
            ref Utf8JsonReader reader,
            Type type,
            JsonSerializerOptions options
        )
        {
            if (
                reader.TokenType != JsonTokenType.String
                || !(reader.ValueSpan.EndsWith("Z"u8) || reader.ValueSpan.EndsWith("+00:00"u8))
                || !reader.TryGetDateTimeOffset(out var instant)
                || instant == DateTimeOffset.MinValue
                || instant == DateTimeOffset.MaxValue
            )
            {
                throw new JsonException();
            }
            return instant;
        }

        public override void Write(
            Utf8JsonWriter writer,
            DateTimeOffset value,
            JsonSerializerOptions options
        ) => writer.WriteStringValue(value);
    }
}
