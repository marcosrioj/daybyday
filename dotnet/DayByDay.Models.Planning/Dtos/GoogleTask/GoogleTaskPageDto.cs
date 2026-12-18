namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskPageDto(bool Connected, GoogleTaskListDto[] Lists, GoogleTaskDto[] Tasks);
