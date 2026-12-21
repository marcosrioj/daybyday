namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskChangePageDto(bool Connected, GoogleTaskChangeDto[] Changes);
