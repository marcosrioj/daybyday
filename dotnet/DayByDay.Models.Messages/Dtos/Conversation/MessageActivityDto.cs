namespace DayByDay.Models.Messages.Dtos.Conversation;

// What rules and OpenAI came to with the messages of the last Days, by step and result, and the newest ones that failed.
public sealed record MessageActivityDto(
    int Days,
    MessageActivityCountDto[] Counts,
    MessageActivityFailureDto[] Failures
);
