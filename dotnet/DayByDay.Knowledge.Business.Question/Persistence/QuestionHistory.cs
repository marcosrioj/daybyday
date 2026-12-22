using System.Text.Json;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;

namespace DayByDay.Knowledge.Business.Question.Persistence;

// The state of a question as stored in its history: enough to restore it exactly.
internal sealed record QuestionSnapshot(
    string Question,
    string? Answer,
    string[] Tags,
    DateTimeOffset CreatedUtc,
    string Source
)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static QuestionSnapshot Of(QuestionEntry entry) =>
        new(
            entry.Question,
            entry.Answer,
            entry.QuestionTags.OrderBy(link => link.Position).Select(link => link.Tag.Name).ToArray(),
            entry.CreatedUtc,
            entry.Source
        );

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public static QuestionSnapshot? Read(string? json) =>
        json == null ? null : JsonSerializer.Deserialize<QuestionSnapshot>(json, Options);

    public static bool SameContent(QuestionSnapshot current, QuestionSnapshot? after) =>
        after != null && Changed(current, after).Length == 0;

    // Names of the fields that differ between two snapshots. A create or delete changes every field.
    public static string[] Changed(QuestionSnapshot? before, QuestionSnapshot? after)
    {
        var names = new List<string>();
        if (before?.Question != after?.Question)
        {
            names.Add("question");
        }
        if (before?.Answer != after?.Answer)
        {
            names.Add("answer");
        }
        if (!(before?.Tags ?? []).SequenceEqual(after?.Tags ?? []))
        {
            names.Add("tags");
        }
        return names.ToArray();
    }
}

internal static class QuestionHistory
{
    // Adds one step to the unit of work. The caller saves it together with the change itself.
    public static void Record(
        KnowledgeDbContext db,
        Guid questionId,
        int version,
        string operation,
        Guid operationId,
        string source,
        QuestionSnapshot? before,
        QuestionSnapshot? after,
        DateTimeOffset now
    ) =>
        db.QuestionVersions.Add(
            new()
            {
                Id = Guid.NewGuid(),
                UserId = db.UserScope,
                QuestionId = questionId,
                RecordVersion = version,
                Operation = operation,
                OperationId = operationId,
                Source = source,
                Agent = db.Agent,
                BeforeJson = before?.ToJson(),
                AfterJson = after?.ToJson(),
                CreatedUtc = now,
            }
        );
}
