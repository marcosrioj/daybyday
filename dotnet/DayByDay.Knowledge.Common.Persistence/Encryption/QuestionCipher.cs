using System.Diagnostics.CodeAnalysis;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Knowledge.Common.Persistence.Text;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Knowledge.Common.Persistence.Encryption;

// How the text of a question, its answer and its history is stored. The key is null for a user who has none yet, whose
// text is plain. Every read and write of these columns goes through here. An open question keeps an empty answer, so the
// database still counts and filters the open ones.
public static class QuestionCipher
{
    private const string Question = "question.question";
    private const string Answer = "question.answer";
    private const string Before = "question_version.before";
    private const string After = "question_version.after";

    public static string OpenQuestion(this UserKey? key, Guid id, string question) =>
        key == null ? question : key.Open(question, id, Question);

    [return: NotNullIfNotNull(nameof(answer))]
    public static string? OpenAnswer(this UserKey? key, Guid id, string? answer) =>
        key == null ? answer : key.Open(answer, id, Answer);

    public static string? OpenBefore(this UserKey? key, QuestionVersionEntry row) =>
        key == null ? row.BeforeJson : key.Open(row.BeforeJson, row.Id, Before);

    public static string? OpenAfter(this UserKey? key, QuestionVersionEntry row) =>
        key == null ? row.AfterJson : key.Open(row.AfterJson, row.Id, After);

    // The same for every way to type one question, so the database finds it by an index while it can read none. Only the
    // key makes it, so a copy of the database confirms no guess. Null without a key.
    public static string? DigestQuestion(this UserKey? key, string question) =>
        key?.Digest(AccentFolding.Plain(question), Question);

    // Encrypts a row that holds plain text, as the last step before it is saved.
    public static void Seal(this UserKey? key, QuestionEntry row)
    {
        if (key != null)
        {
            row.Digest = key.DigestQuestion(row.Question);
            row.Question = key.Seal(row.Question, row.Id, Question);
            row.Answer = key.Seal(row.Answer, row.Id, Answer);
        }
    }

    public static void Seal(this UserKey? key, QuestionVersionEntry row)
    {
        if (key != null)
        {
            row.BeforeJson = key.Seal(row.BeforeJson, row.Id, Before);
            row.AfterJson = key.Seal(row.AfterJson, row.Id, After);
        }
    }

    // Makes a row readable in memory, for the work that moves rows: a backup and a new key. Never save such a row.
    public static void Open(this UserKey? key, QuestionEntry row)
    {
        row.Digest = null;
        row.Question = key.OpenQuestion(row.Id, row.Question);
        row.Answer = key.OpenAnswer(row.Id, row.Answer);
    }

    public static void Open(this UserKey? key, QuestionVersionEntry row)
    {
        row.BeforeJson = key.OpenBefore(row);
        row.AfterJson = key.OpenAfter(row);
    }
}
