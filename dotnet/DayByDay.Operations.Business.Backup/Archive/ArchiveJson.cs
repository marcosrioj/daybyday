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

    // Freeze the archive columns. EF navigation graphs and future entity properties stay outside the file.
    private static void SelectColumns(JsonTypeInfo type)
    {
        string[]? columns = type.Type switch
        {
            var t when t == typeof(BackupSnapshot) =>
            [
                "createdUtc",
                "activity",
                "questions",
                "tags",
                "questionTags",
                "settings",
                "questionVersions",
                "planning",
            ],
            var t when t == typeof(SnapshotV3) =>
            [
                "createdUtc",
                "activity",
                "questions",
                "tags",
                "questionTags",
                "settings",
            ],
            var t when t == typeof(SnapshotV2) =>
            [
                "createdUtc",
                "activity",
                "questions",
                "tags",
                "questionTags",
            ],
            var t when t == typeof(BackupSettings) => ["mail", "openAi"],
            var t when t == typeof(BackupMailSettings) =>
            [
                "topic",
                "subscription",
                "serviceAccount",
                "triageEnabled",
                "taskListId",
                "zone",
            ],
            var t when t == typeof(BackupLegacyOpenAiSettings) =>
            [
                "provider",
                "chatGptModel",
                "chatGptEffort",
                "platformModel",
                "platformEffort",
            ],
            var t when t == typeof(ActivityEntry) =>
            [
                "id",
                "interactionId",
                "source",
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
            ],
            var t when t == typeof(QuestionVersionEntry) =>
            [
                "id",
                "questionId",
                "recordVersion",
                "operation",
                "operationId",
                "source",
                "beforeJson",
                "afterJson",
                "createdUtc",
                "undoneUtc",
            ],
            var t when t == typeof(PlanningBackup) =>
            [
                "taskLists",
                "calendars",
                "tasks",
                "taskItems",
                "events",
                "attachments",
                "versions",
            ],
            var t when t == typeof(TaskListEntry) =>
            [
                "id",
                "userId",
                "title",
                "position",
                "version",
                "createdUtc",
                "updatedUtc",
                "deletedUtc",
                "googleId",
                "googleEtag",
                "syncState",
                "lastSyncedUtc",
            ],
            var t when t == typeof(CalendarEntry) =>
            [
                "id",
                "userId",
                "title",
                "zone",
                "primary",
                "version",
                "createdUtc",
                "updatedUtc",
                "deletedUtc",
                "googleId",
                "googleEtag",
                "syncState",
                "lastSyncedUtc",
            ],
            var t when t == typeof(TaskEntry) =>
            [
                "id",
                "userId",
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
                "googleId",
                "googleEtag",
                "syncState",
                "lastSyncedUtc",
            ],
            var t when t == typeof(TaskItemEntry) =>
            [
                "id",
                "userId",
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
                "userId",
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
                "googleId",
                "googleEtag",
                "syncState",
                "lastSyncedUtc",
            ],
            var t when t == typeof(AttachmentEntry) =>
            [
                "id",
                "userId",
                "ownerKind",
                "ownerId",
                "fileName",
                "contentType",
                "sizeBytes",
                "sha256",
                "content",
                "createdUtc",
            ],
            var t when t == typeof(RecordVersionEntry) =>
            [
                "id",
                "userId",
                "kind",
                "recordId",
                "recordVersion",
                "operation",
                "operationId",
                "source",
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
                // Older archives can omit changesJson. A new archive leaves the retired OpenAI settings out.
                if (
                    type.Type == typeof(ActivityEntry) && property.Name == "changesJson"
                    || type.Type == typeof(BackupSettings) && property.Name == "openAi"
                )
                {
                    property.ShouldSerialize = (_, value) => value != null;
                }
                else
                {
                    property.IsRequired = true;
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
