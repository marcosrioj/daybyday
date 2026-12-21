namespace DayByDay.Models.Knowledge.Dtos.Question;

// A partial edit of a question. Version is required. Absent leaves a field unchanged and null clears the answer.
// AnswerAppend adds text after the current answer. Tags, when sent, replace the whole list.
public sealed class QuestionPatchDto
{
    private readonly HashSet<string> present = [];

    // True when the caller sent the field, even as null.
    public bool Has(string field) => present.Contains(field);

    private int? versionValue;
    public int? Version
    {
        get => versionValue;
        set
        {
            versionValue = value;
            present.Add(nameof(Version));
        }
    }

    private string? questionValue;
    public string? Question
    {
        get => questionValue;
        set
        {
            questionValue = value;
            present.Add(nameof(Question));
        }
    }

    private string? answerValue;
    public string? Answer
    {
        get => answerValue;
        set
        {
            answerValue = value;
            present.Add(nameof(Answer));
        }
    }

    private string? answerAppendValue;
    public string? AnswerAppend
    {
        get => answerAppendValue;
        set
        {
            answerAppendValue = value;
            present.Add(nameof(AnswerAppend));
        }
    }

    private string[]? tagsValue;
    public string[]? Tags
    {
        get => tagsValue;
        set
        {
            tagsValue = value;
            present.Add(nameof(Tags));
        }
    }
}
