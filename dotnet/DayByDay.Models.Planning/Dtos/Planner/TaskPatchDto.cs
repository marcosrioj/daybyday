namespace DayByDay.Models.Planning.Dtos.Planner;

// A partial edit of a task. Etag is required. Every other field is optional: absent leaves it unchanged,
// null clears it where a task may be empty. DescriptionAppend adds text after the current description.
public sealed class TaskPatchDto
{
    private readonly HashSet<string> present = [];

    // True when the caller sent the field, even as null. An absent field is left alone and a null clears it.
    public bool Has(string field) => present.Contains(field);

    private string? etagValue;
    public string? Etag
    {
        get => etagValue;
        set
        {
            etagValue = value;
            present.Add(nameof(Etag));
        }
    }

    // Moves the task to another list.
    private string? listIdValue;
    public string? ListId
    {
        get => listIdValue;
        set
        {
            listIdValue = value;
            present.Add(nameof(ListId));
        }
    }

    private string? titleValue;
    public string? Title
    {
        get => titleValue;
        set
        {
            titleValue = value;
            present.Add(nameof(Title));
        }
    }

    private string? descriptionValue;
    public string? Description
    {
        get => descriptionValue;
        set
        {
            descriptionValue = value;
            present.Add(nameof(Description));
        }
    }

    private string? descriptionAppendValue;
    public string? DescriptionAppend
    {
        get => descriptionAppendValue;
        set
        {
            descriptionAppendValue = value;
            present.Add(nameof(DescriptionAppend));
        }
    }

    private DateOnly? dueDateValue;
    public DateOnly? DueDate
    {
        get => dueDateValue;
        set
        {
            dueDateValue = value;
            present.Add(nameof(DueDate));
        }
    }

    private DateOnly? deadlineValue;
    public DateOnly? Deadline
    {
        get => deadlineValue;
        set
        {
            deadlineValue = value;
            present.Add(nameof(Deadline));
        }
    }

    // The earlier update contract cleared a deadline with this flag. It is the same as sending deadline null.
    private bool? clearDeadlineValue;
    public bool? ClearDeadline
    {
        get => clearDeadlineValue;
        set
        {
            clearDeadlineValue = value;
            present.Add(nameof(ClearDeadline));
        }
    }

    private bool? completedValue;
    public bool? Completed
    {
        get => completedValue;
        set
        {
            completedValue = value;
            present.Add(nameof(Completed));
        }
    }

    // 0 none, 1 low, 2 medium, 3 high.
    private int? priorityValue;
    public int? Priority
    {
        get => priorityValue;
        set
        {
            priorityValue = value;
            present.Add(nameof(Priority));
        }
    }

    private int? estimateMinutesValue;
    public int? EstimateMinutes
    {
        get => estimateMinutesValue;
        set
        {
            estimateMinutesValue = value;
            present.Add(nameof(EstimateMinutes));
        }
    }

    // Replaces the list. null or [] clears it.
    private TaskReminderDto[]? remindersValue;
    public TaskReminderDto[]? Reminders
    {
        get => remindersValue;
        set
        {
            remindersValue = value;
            present.Add(nameof(Reminders));
        }
    }

    private string? parentIdValue;
    public string? ParentId
    {
        get => parentIdValue;
        set
        {
            parentIdValue = value;
            present.Add(nameof(ParentId));
        }
    }

    // An RRULE such as FREQ=WEEKLY;BYDAY=MO. null clears it.
    private string? recurrenceValue;
    public string? Recurrence
    {
        get => recurrenceValue;
        set
        {
            recurrenceValue = value;
            present.Add(nameof(Recurrence));
        }
    }
}
