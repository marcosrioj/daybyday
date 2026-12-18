using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using DayByDay.Automation.Common.Persistence.Entities;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Operations.Business.Backup.Archive;

internal static class ArchiveJson
{
    public static readonly JsonSerializerOptions Nested = new()
    {
        MaxDepth = 6,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new UtcInstantConverter() },
    };

    public static readonly JsonSerializerOptions File = new(Nested)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { SelectColumns } },
    };

    // Freeze the v1 columns. EF navigation graphs and future entity properties stay outside the file.
    private static void SelectColumns(JsonTypeInfo type)
    {
        string[]? columns = type.Type switch
        {
            var t when t == typeof(BackupSnapshot) =>
            [
                "createdUtc",
                "routines",
                "runs",
                "activity",
                "questions",
                "tags",
                "questionTags",
            ],
            var t when t == typeof(RoutineRow) => ["id", "version", "definition"],
            var t when t == typeof(RunRow) =>
            [
                "id",
                "routineId",
                "scheduledUtc",
                "finishedUtc",
                "status",
                "ticket",
                "result",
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
                // Earlier v1 archives omitted changesJson. Keep their normalized checksum unchanged.
                if (type.Type == typeof(ActivityEntry) && property.Name == "changesJson")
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
