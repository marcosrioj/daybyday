namespace DayByDay.Models.Planning.Dtos.Overview;

// Without a cursor the reply is the starting point: Initial is true and Changes is empty.
// HasMore means the page was full. Call again with the new cursor.
public sealed record ChangesDto(
    string Cursor,
    bool Initial,
    ChangeDto[] Changes,
    bool HasMore,
    string[] Skipped,
    string[] Unavailable
);
