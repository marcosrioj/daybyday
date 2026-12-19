namespace DayByDay.Models.Assistant.Dtos.ChatGpt;

// Efforts are listed from the lowest to the highest fixed reasoning level the model reports.
public sealed record ChatGptModelDto(string Id, string Title, string[] Efforts);
